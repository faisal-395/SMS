using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Academics;
using SchoolMS.Application.Attendance;
using SchoolMS.Application.Common;
using SchoolMS.Application.Fees;
using SchoolMS.Application.Payroll;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Fees;
using SchoolMS.Domain.Messaging;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Dashboard;

/// <summary>Role-based landing page figures. Each section is computed only when the user may see it.</summary>
public sealed class DashboardService(IAppDbContextFactory dbFactory, ICurrentUser user, IClock clock, AccessScope scope, FeeReportService feeReports)
{
    public DashboardKind KindForUser()
    {
        if (user.IsInRole(Roles.Admin) || user.IsInRole(Roles.Principal) || user.IsInRole(Roles.Vendor)) return DashboardKind.Admin;
        if (user.IsInRole(Roles.Accountant)) return DashboardKind.Accountant;
        if (user.IsInRole(Roles.Teacher)) return DashboardKind.Teacher;
        return DashboardKind.Basic;
    }

    public async Task<AdminDashboard> AdminAsync(CancellationToken ct = default)
    {
        user.Demand(Permissions.Reports.View);
        var today = clock.Today;
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        await using var db = dbFactory.Create();
        var sessionId = await ActiveSessionAsync(db, ct);

        var strength = sessionId is { } sid
            ? (await db.Enrollments.AsNoTracking().Where(e => e.SessionId == sid && e.Student!.Status == StudentStatus.Active)
                    .GroupBy(e => new { e.Section!.Class!.Name, e.Section.Class.DisplayOrder })
                    .Select(g => new { g.Key.Name, g.Key.DisplayOrder, Boys = g.Count(e => e.Student!.Gender == Gender.Male), Girls = g.Count(e => e.Student!.Gender != Gender.Male) })
                    .ToListAsync(ct))
                .OrderBy(x => x.DisplayOrder).Select(x => new ClassStrength(x.Name, x.Boys, x.Girls)).ToList()
            : [];

        var attendance = await TodayAsync(db, sessionId, today, ct);
        var fees = await FeesAsync(db, today, ct);
        var trend = await TrendAsync(db, monthStart, 6, ct);
        var admissions = await db.Students.CountAsync(s => s.AdmissionDate >= monthStart && s.AdmissionDate <= today, ct);
        var withdrawals = await db.Withdrawals.CountAsync(w => w.WithdrawalDate >= monthStart && w.WithdrawalDate <= today, ct);
        var staffOnRoll = await db.Staff.CountAsync(s => StaffStatuses.OnRoll.Contains(s.Status) && s.JoinDate <= today, ct);
        var staffToday = await db.StaffAttendance.Where(a => a.Date == today).Select(a => a.Status).ToListAsync(ct);
        var sms = await db.SmsOutbox.Where(m => m.Status == SmsStatus.Pending || m.Status == SmsStatus.Failed)
            .GroupBy(m => m.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);

        return new AdminDashboard(strength.Sum(s => s.Total), strength, attendance, fees, trend, admissions, withdrawals,
            staffToday.Count(s => s is AttendanceStatus.Present or AttendanceStatus.Late), staffOnRoll, staffToday.Count > 0,
            sms.FirstOrDefault(s => s.Key == SmsStatus.Pending)?.Count ?? 0, sms.FirstOrDefault(s => s.Key == SmsStatus.Failed)?.Count ?? 0);
    }

    public async Task<AccountantDashboard> AccountantAsync(CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Reports);
        var today = clock.Today;
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        await using var db = dbFactory.Create();
        var fees = await FeesAsync(db, today, ct);
        var defaulters = (await feeReports.DefaultersAsync(new DefaulterFilter(), ct)).OrderByDescending(d => d.Outstanding).Take(8).ToList();
        var recent = (await db.Payments.AsNoTracking().Where(p => !p.IsReversed).OrderByDescending(p => p.Date).ThenByDescending(p => p.CreatedAt).Take(8)
                .Select(p => new
                {
                    p.StudentId, p.ReceiptNo, p.Student!.FullName, p.Amount, p.Date, p.CreatedBy,
                    Label = p.Student.Enrollments.OrderByDescending(e => e.Session!.StartDate).Select(e => e.Section!.Class!.Name + " - " + e.Section.Name).FirstOrDefault(),
                }).ToListAsync(ct))
            .Select(p => new RecentPayment(p.StudentId, p.ReceiptNo, p.FullName, p.Label, p.Amount, p.Date, p.CreatedBy)).ToList();
        var daily = await db.Payments.Where(p => !p.IsReversed && p.Date >= monthStart && p.Date <= today)
            .GroupBy(p => p.Date).Select(g => new DayCollection(g.Key, g.Sum(p => p.Amount))).ToListAsync(ct);
        var days = Enumerable.Range(0, today.Day).Select(i => monthStart.AddDays(i))
            .Select(d => daily.FirstOrDefault(x => x.Date == d) ?? new DayCollection(d, 0)).ToList();
        return new AccountantDashboard(fees, defaulters, recent, days, await TrendAsync(db, monthStart, 6, ct));
    }

    public async Task<TeacherDashboard> TeacherAsync(CancellationToken ct = default)
    {
        var today = clock.Today;
        await using var db = dbFactory.Create();
        var sessionId = await ActiveSessionAsync(db, ct);
        var name = user.StaffId is { } me ? await db.Staff.Where(s => s.Id == me).Select(s => s.FullName).FirstOrDefaultAsync(ct) : null;
        var settings = await AttendanceQueries.SettingsAsync(db, ct);
        var holidays = await AttendanceQueries.HolidaysAsync(db, today, today, ct);
        var kind = AttendanceRules.KindOf(today, settings.WeeklyOff, holidays);
        if (sessionId is not { } sid || user.StaffId is not { } staffId)
            return new TeacherDashboard(name, kind, holidays.GetValueOrDefault(today), [], []);

        var allowed = await scope.AllowedSectionIdsAsync(sid, ct);
        var sectionIds = allowed?.ToList() ?? [];
        var assignments = await db.TeacherAssignments.AsNoTracking().Where(a => a.SessionId == sid && a.StaffId == staffId)
            .Select(a => new { a.SectionId, a.SubjectId, Subject = a.Subject!.Name }).ToListAsync(ct);
        var sections = await db.Sections.AsNoTracking().Where(s => sectionIds.Contains(s.Id))
            .OrderBy(s => s.Class!.DisplayOrder).ThenBy(s => s.Name)
            .Select(s => new
            {
                s.Id, s.ClassId, Label = s.Class!.Name + " - " + s.Name, IsClassTeacher = s.ClassTeacherId == staffId,
                Students = db.Enrollments.Count(e => e.SessionId == sid && e.SectionId == s.Id && e.Student!.Status == StudentStatus.Active),
                Marked = db.StudentAttendance.Count(a => a.SectionId == s.Id && a.Date == today),
                Absent = db.StudentAttendance.Count(a => a.SectionId == s.Id && a.Date == today && a.Status == AttendanceStatus.Absent),
            }).ToListAsync(ct);
        var rows = sections.Select(s => new TeacherSection(s.Id, s.Label, s.IsClassTeacher, s.Students, s.Marked > 0, s.Absent,
            assignments.Where(a => a.SectionId == s.Id).Select(a => a.Subject).OrderBy(x => x).ToList())).ToList();

        // Pending marks: papers of unpublished terms, already held (or undated), for this teacher's subjects.
        var classes = sections.ToDictionary(s => s.Id, s => s.ClassId);
        var papers = await db.ExamPapers.AsNoTracking()
            .Where(p => p.Term!.SessionId == sid && !p.Term.IsPublished && (p.Date == null || p.Date <= today))
            .Select(p => new { p.Id, p.TermId, TermName = p.Term!.Name, p.Term.DisplayOrder, p.ClassId, p.SubjectId, Subject = p.Subject!.Name }).ToListAsync(ct);
        var pending = new List<PendingMarks>();
        foreach (var a in assignments)
        {
            if (!classes.TryGetValue(a.SectionId, out var classId)) continue;
            var section = sections.First(s => s.Id == a.SectionId);
            foreach (var p in papers.Where(p => p.ClassId == classId && p.SubjectId == a.SubjectId).OrderBy(p => p.DisplayOrder))
            {
                var entered = await db.Marks.CountAsync(m => m.PaperId == p.Id
                    && db.Enrollments.Any(e => e.SessionId == sid && e.SectionId == a.SectionId && e.StudentId == m.StudentId && e.Student!.Status == StudentStatus.Active), ct);
                if (entered < section.Students)
                    pending.Add(new PendingMarks(p.TermId, p.TermName, a.SectionId, section.Label, a.SubjectId, p.Subject, entered, section.Students));
            }
        }
        return new TeacherDashboard(name, kind, holidays.GetValueOrDefault(today), rows, pending);
    }

    // ---- shared pieces ----

    private static Task<Guid?> ActiveSessionAsync(IAppDbContext db, CancellationToken ct) =>
        db.AcademicSessions.AsNoTracking().OrderByDescending(s => s.IsActive).ThenByDescending(s => s.StartDate).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);

    private static async Task<TodayAttendance> TodayAsync(IAppDbContext db, Guid? sessionId, DateOnly today, CancellationToken ct)
    {
        var settings = await AttendanceQueries.SettingsAsync(db, ct);
        var holidays = await AttendanceQueries.HolidaysAsync(db, today, today, ct);
        var kind = AttendanceRules.KindOf(today, settings.WeeklyOff, holidays);
        var statuses = await db.StudentAttendance.Where(a => a.Date == today).Select(a => new { a.SectionId, a.Status }).ToListAsync(ct);
        var total = sessionId is { } sid
            ? await db.Enrollments.Where(e => e.SessionId == sid && e.Student!.Status == StudentStatus.Active).Select(e => e.SectionId).Distinct().CountAsync(ct)
            : 0;
        return new TodayAttendance(kind, holidays.GetValueOrDefault(today), AttendanceCounts.From(statuses.Select(s => s.Status)),
            statuses.Select(s => s.SectionId).Distinct().Count(), total);
    }

    private static async Task<FeeOverview> FeesAsync(IAppDbContext db, DateOnly today, CancellationToken ct)
    {
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var paid = db.Payments.Where(p => !p.IsReversed);
        var todayRows = await paid.Where(p => p.Date == today).Select(p => p.Amount).ToListAsync(ct);
        var month = await paid.Where(p => p.Date >= monthStart && p.Date <= today).SumAsync(p => (decimal?)p.Amount, ct) ?? 0;
        var billed = await db.FeeVoucherLines.Where(l => l.Voucher!.Month == monthStart).SumAsync(l => (decimal?)l.Net, ct) ?? 0;
        var unpaid = db.FeeVouchers.Where(v => v.Status != VoucherStatus.Paid && v.Student!.Status == StudentStatus.Active);
        var totals = await FeeQueries.VoucherTotalsAsync(db, unpaid, ct);
        var overdue = await unpaid.Where(v => v.DueDate < today).Select(v => new { v.Id, v.StudentId }).ToListAsync(ct);
        var defaulters = overdue.Where(v => (totals.GetValueOrDefault(v.Id)?.Balance ?? 0) > 0).Select(v => v.StudentId).Distinct().Count();
        return new FeeOverview(todayRows.Sum(), todayRows.Count, month, billed, totals.Values.Sum(t => t.Balance), defaulters);
    }

    private static async Task<IReadOnlyList<MonthFee>> TrendAsync(IAppDbContext db, DateOnly thisMonth, int months, CancellationToken ct)
    {
        var from = thisMonth.AddMonths(-(months - 1));
        var billed = await db.FeeVoucherLines.Where(l => l.Voucher!.Month >= from && l.Voucher.Month <= thisMonth)
            .GroupBy(l => l.Voucher!.Month).Select(g => new { g.Key, Sum = g.Sum(l => l.Net) }).ToListAsync(ct);
        var to = thisMonth.AddMonths(1);
        var collected = (await db.Payments.Where(p => !p.IsReversed && p.Date >= from && p.Date < to).Select(p => new { p.Date, p.Amount }).ToListAsync(ct))
            .GroupBy(p => new DateOnly(p.Date.Year, p.Date.Month, 1)).ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        return Enumerable.Range(0, months).Select(i => from.AddMonths(i))
            .Select(m => new MonthFee(m, billed.FirstOrDefault(b => b.Key == m)?.Sum ?? 0, collected.GetValueOrDefault(m))).ToList();
    }
}
