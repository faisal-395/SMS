using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Academics;
using SchoolMS.Application.Common;
using SchoolMS.Application.Messaging;
using SchoolMS.Application.Printing;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Attendance;

/// <summary>Monthly register, attendance % and the daily absentee list.</summary>
public sealed class AttendanceReportService(
    IAppDbContextFactory dbFactory, ICurrentUser user, AccessScope scope, IClock clock,
    ICurrentSchool school, StoragePaths paths, IPdfRenderer pdf, IExcelService excel)
{
    public async Task<AttendanceRegister> RegisterAsync(Guid sectionId, DateOnly month, CancellationToken ct = default)
    {
        user.Demand(Permissions.Attendance.Reports);
        var first = new DateOnly(month.Year, month.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        await using var db = dbFactory.Create();
        var session = await AttendanceQueries.SessionForAsync(db, first, ct);
        await scope.EnsureSectionAsync(session.Id, sectionId, ct);
        var settings = await AttendanceQueries.SettingsAsync(db, ct);
        var holidays = await AttendanceQueries.HolidaysAsync(db, first, last, ct);
        var label = await AttendanceQueries.SectionLabelAsync(db, sectionId, ct);

        var records = await db.StudentAttendance.AsNoTracking()
            .Where(a => a.SectionId == sectionId && a.Date >= first && a.Date <= last)
            .Select(a => new { a.StudentId, a.Date, a.Status }).ToListAsync(ct);
        var recordIds = records.Select(r => r.StudentId).Distinct().ToList();
        var students = await db.Students.AsNoTracking()
            .Where(s => AttendanceQueries.SheetEnrollments(db, session.Id, sectionId, last).Any(e => e.StudentId == s.Id) || recordIds.Contains(s.Id))
            .Select(s => new { s.Id, s.AdmissionNo, s.FullName, RollNo = s.Enrollments.Where(e => e.SessionId == session.Id).Select(e => e.RollNo).FirstOrDefault() })
            .ToListAsync(ct);

        var dayCount = last.Day;
        var byStudent = records.GroupBy(r => r.StudentId).ToDictionary(g => g.Key, g => g.ToDictionary(r => r.Date.Day, r => r.Status));
        var days = Enumerable.Range(1, dayCount).Select(d =>
        {
            var date = first.AddDays(d - 1);
            var marked = records.Where(r => r.Date == date).ToList();
            return new RegisterDay(date, AttendanceRules.KindOf(date, settings.WeeklyOff, holidays), holidays.GetValueOrDefault(date),
                marked.Count(r => r.Status is AttendanceStatus.Present or AttendanceStatus.Late), marked.Count);
        }).ToList();

        var rows = students
            .OrderBy(s => int.TryParse(s.RollNo, out var n) ? n : int.MaxValue).ThenBy(s => s.RollNo).ThenBy(s => s.FullName)
            .Select(s =>
            {
                var map = byStudent.GetValueOrDefault(s.Id) ?? [];
                var cells = Enumerable.Range(1, dayCount).Select(d => map.TryGetValue(d, out var st) ? st : (AttendanceStatus?)null).ToList();
                var counted = map.Where(kv => days[kv.Key - 1].Kind != DayKind.Holiday).Select(kv => kv.Value);
                return new RegisterRow(s.Id, s.RollNo, s.AdmissionNo, s.FullName, cells, AttendanceCounts.From(counted));
            }).ToList();
        return new AttendanceRegister(sectionId, label, session.Name, first, days, rows);
    }

    public async Task<byte[]> RegisterPdfAsync(Guid sectionId, DateOnly month, CancellationToken ct = default)
    {
        var register = await RegisterAsync(sectionId, month, ct);
        return pdf.AttendanceRegister(new AttendanceRegisterData(PrintHelpers.Header(school, paths), register));
    }

    public async Task<byte[]> RegisterExcelAsync(Guid sectionId, DateOnly month, CancellationToken ct = default)
    {
        var r = await RegisterAsync(sectionId, month, ct);
        var headers = new List<string> { "Roll", "Adm. no", "Name" };
        headers.AddRange(r.Days.Select(d => d.Date.Day.ToString()));
        headers.AddRange(["P", "A", "L", "Lv", "%"]);
        var rows = r.Rows.Select(x =>
        {
            var row = new List<object?> { x.RollNo, x.AdmissionNo, x.Name };
            row.AddRange(x.Cells.Select((c, i) => (object?)(c is { } s ? AttendanceRules.Code(s) : r.Days[i].Kind == DayKind.School ? null : "-")));
            row.AddRange([x.Counts.Present, x.Counts.Absent, x.Counts.Late, x.Counts.Leave, x.Counts.Percent]);
            return (IReadOnlyList<object?>)row;
        });
        return excel.Write(new ExcelSheet("Register", headers, rows, Title: $"Attendance register {r.SectionLabel} — {r.Month:MMMM yyyy}"));
    }

    public async Task<byte[]> PercentagesExcelAsync(PercentFilter f, CancellationToken ct = default)
    {
        var rows = await PercentagesAsync(f, ct);
        return excel.Write(new ExcelSheet("Attendance %",
            ["Adm. no", "Name", "Father", "Class", "Mobile", "Present", "Absent", "Late", "Leave", "%"],
            rows.Select(x => (IReadOnlyList<object?>)[x.AdmissionNo, x.Name, x.FatherName, x.ClassLabel, x.GuardianMobile,
                x.Counts.Present, x.Counts.Absent, x.Counts.Late, x.Counts.Leave, x.Counts.Percent]),
            Title: $"Attendance percentage {f.From:dd-MMM-yyyy} to {f.To:dd-MMM-yyyy}"));
    }

    public async Task<byte[]> DailyExcelAsync(DateOnly date, Guid? classId = null, CancellationToken ct = default)
    {
        var d = await DailyAsync(date, classId, ct);
        return excel.Write(
            new ExcelSheet("Absentees", ["Adm. no", "Name", "Father", "Class", "Status", "Remarks", "Mobile", "SMS"],
                d.Absentees.Select(x => (IReadOnlyList<object?>)[x.AdmissionNo, x.Name, x.FatherName, x.ClassLabel, x.Status.ToString(), x.Remarks, x.GuardianMobile, x.SmsStatus]),
                Title: $"Absentees {date:dd-MMM-yyyy}"),
            new ExcelSheet("Not marked", ["Section", "Class teacher", "Students"],
                d.Unmarked.Select(x => (IReadOnlyList<object?>)[x.Label, x.ClassTeacher, x.Students]),
                Title: $"Sections without attendance {date:dd-MMM-yyyy}"));
    }

    public async Task<IReadOnlyList<PercentRow>> PercentagesAsync(PercentFilter f, CancellationToken ct = default)
    {
        user.Demand(Permissions.Attendance.Reports);
        if (f.To < f.From) throw new BusinessRuleException("'To' must be on or after 'From'.");
        await using var db = dbFactory.Create();
        var session = await AttendanceQueries.SessionForAsync(db, f.To, ct);
        var allowed = await scope.AllowedSectionIdsAsync(session.Id, ct);
        var holidays = await AttendanceQueries.HolidaysAsync(db, f.From, f.To, ct);

        var enrollments = db.Enrollments.AsNoTracking().Where(e => e.SessionId == session.Id && e.Student!.Status == StudentStatus.Active);
        if (f.SectionId is { } sid) enrollments = enrollments.Where(e => e.SectionId == sid);
        else if (f.ClassId is { } cid) enrollments = enrollments.Where(e => e.Section!.ClassId == cid);
        if (allowed is not null) enrollments = enrollments.Where(e => allowed.Contains(e.SectionId));

        var students = await enrollments.Select(e => new
        {
            e.StudentId, e.Student!.AdmissionNo, e.Student.FullName, e.Student.FatherName, e.Student.Guardian!.Mobile,
            ClassName = e.Section!.Class!.Name, Order = e.Section.Class.DisplayOrder, Section = e.Section.Name, e.RollNo,
        }).ToListAsync(ct);
        var ids = students.Select(s => s.StudentId).ToList();
        // Counted in the database: a session of daily attendance for 2,000 students is ~400k rows.
        var holidayDates = holidays.Keys.ToList();
        var grouped = await db.StudentAttendance.AsNoTracking()
            .Where(a => ids.Contains(a.StudentId) && a.Date >= f.From && a.Date <= f.To && !holidayDates.Contains(a.Date))
            .GroupBy(a => new { a.StudentId, a.Status })
            .Select(g => new { g.Key.StudentId, g.Key.Status, Count = g.Count() })
            .ToListAsync(ct);
        var counts = grouped.GroupBy(r => r.StudentId).ToDictionary(g => g.Key, g => g.Aggregate(AttendanceCounts.Zero,
            (c, r) => r.Status switch
            {
                AttendanceStatus.Present => c with { Present = c.Present + r.Count },
                AttendanceStatus.Absent => c with { Absent = c.Absent + r.Count },
                AttendanceStatus.Late => c with { Late = c.Late + r.Count },
                _ => c with { Leave = c.Leave + r.Count },
            }));

        return students
            .OrderBy(s => s.Order).ThenBy(s => s.Section).ThenBy(s => int.TryParse(s.RollNo, out var n) ? n : int.MaxValue).ThenBy(s => s.FullName)
            .Select(s => new PercentRow(s.StudentId, s.AdmissionNo, s.FullName, s.FatherName, $"{s.ClassName} - {s.Section}", s.Mobile,
                counts.GetValueOrDefault(s.StudentId) ?? AttendanceCounts.Zero))
            .Where(r => f.Below is not { } below || (r.Counts.Percent is { } p && p < below))
            .ToList();
    }

    public async Task<DailyAttendance> DailyAsync(DateOnly date, Guid? classId = null, CancellationToken ct = default)
    {
        user.Demand(Permissions.Attendance.Reports);
        await using var db = dbFactory.Create();
        var session = await AttendanceQueries.SessionForAsync(db, date, ct);
        var allowed = await scope.AllowedSectionIdsAsync(session.Id, ct);
        var settings = await AttendanceQueries.SettingsAsync(db, ct);
        var holidays = await AttendanceQueries.HolidaysAsync(db, date, date, ct);

        var records = db.StudentAttendance.AsNoTracking().Where(a => a.Date == date);
        if (classId is { } cid) records = records.Where(a => a.Section!.ClassId == cid);
        if (allowed is not null) records = records.Where(a => allowed.Contains(a.SectionId));
        var statuses = await records.Select(a => a.Status).ToListAsync(ct);

        var absent = await records.Where(a => a.Status != AttendanceStatus.Present)
            .Select(a => new
            {
                a.StudentId, a.Student!.AdmissionNo, a.Student.FullName, a.Student.FatherName,
                ClassName = a.Section!.Class!.Name, Order = a.Section.Class.DisplayOrder, Section = a.Section.Name,
                a.Status, a.Remarks, a.Student.Guardian!.Mobile,
            }).ToListAsync(ct);
        var keys = absent.Select(a => SmsQueue.AbsentKey(a.StudentId, date)).ToList();
        var sms = await db.SmsOutbox.AsNoTracking().Where(m => m.DedupeKey != null && keys.Contains(m.DedupeKey))
            .Select(m => new { m.DedupeKey, m.Status }).ToDictionaryAsync(m => m.DedupeKey!, m => m.Status.ToString(), ct);
        var rows = absent
            .Select(a => new AbsenteeRow(a.StudentId, a.AdmissionNo, a.FullName, a.FatherName, $"{a.ClassName} - {a.Section}", a.Order,
                a.Status, a.Remarks, a.Mobile, sms.GetValueOrDefault(SmsQueue.AbsentKey(a.StudentId, date))))
            .OrderBy(r => r.ClassOrder).ThenBy(r => r.ClassLabel).ThenBy(r => r.Status).ThenBy(r => r.Name).ToList();

        // Sections with students that have no attendance yet for the day.
        var sections = db.Sections.AsNoTracking().Where(s => db.Enrollments.Any(e => e.SectionId == s.Id && e.SessionId == session.Id && e.Student!.Status == StudentStatus.Active));
        if (classId is { } c) sections = sections.Where(s => s.ClassId == c);
        if (allowed is not null) sections = sections.Where(s => allowed.Contains(s.Id));
        var unmarked = await sections.Where(s => !db.StudentAttendance.Any(a => a.SectionId == s.Id && a.Date == date))
            .OrderBy(s => s.Class!.DisplayOrder).ThenBy(s => s.Name)
            .Select(s => new UnmarkedSection(s.Id, s.Class!.Name + " - " + s.Name, s.ClassTeacher != null ? s.ClassTeacher.FullName : null,
                db.Enrollments.Count(e => e.SectionId == s.Id && e.SessionId == session.Id && e.Student!.Status == StudentStatus.Active)))
            .ToListAsync(ct);

        return new DailyAttendance(date, AttendanceRules.KindOf(date, settings.WeeklyOff, holidays), holidays.GetValueOrDefault(date),
            AttendanceCounts.From(statuses), rows, unmarked);
    }

    /// <summary>A student's attendance for the session that contains today (or the session given).</summary>
    public async Task<StudentAttendanceSummary> StudentSummaryAsync(Guid studentId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Attendance.Reports);
        await using var db = dbFactory.Create();
        var today = clock.Today;
        var session = await db.AcademicSessions.AsNoTracking().Where(s => s.StartDate <= today && s.EndDate >= today).OrderByDescending(s => s.IsActive).FirstOrDefaultAsync(ct)
            ?? await db.AcademicSessions.AsNoTracking().OrderByDescending(s => s.IsActive).ThenByDescending(s => s.StartDate).FirstOrDefaultAsync(ct)
            ?? throw new BusinessRuleException("No academic session has been set up.");
        if (scope.IsRestricted)
        {
            var sectionId = await db.Enrollments.Where(e => e.StudentId == studentId && e.SessionId == session.Id).Select(e => (Guid?)e.SectionId).FirstOrDefaultAsync(ct);
            if (sectionId is not { } sid) throw new ForbiddenException();
            await scope.EnsureSectionAsync(session.Id, sid, ct);
        }

        var holidays = await AttendanceQueries.HolidaysAsync(db, session.StartDate, session.EndDate, ct);
        var records = await db.StudentAttendance.AsNoTracking()
            .Where(a => a.StudentId == studentId && a.Date >= session.StartDate && a.Date <= session.EndDate)
            .Select(a => new { a.Date, a.Status, a.Remarks }).ToListAsync(ct);
        var counted = records.Where(r => !holidays.ContainsKey(r.Date)).ToList();
        var months = counted.GroupBy(r => new DateOnly(r.Date.Year, r.Date.Month, 1)).OrderBy(g => g.Key)
            .Select(g => new StudentMonthAttendance(g.Key, AttendanceCounts.From(g.Select(r => r.Status)))).ToList();
        var recent = records.Where(r => r.Status != AttendanceStatus.Present).OrderByDescending(r => r.Date).Take(15)
            .Select(r => new StudentDayAttendance(r.Date, r.Status, DayKind.School, null, r.Remarks)).ToList();
        return new StudentAttendanceSummary(session.Name, AttendanceCounts.From(counted.Select(r => r.Status)), months, recent);
    }

    /// <summary>Day-by-day view of one month for a student (calendar).</summary>
    public async Task<IReadOnlyList<StudentDayAttendance>> StudentMonthAsync(Guid studentId, DateOnly month, CancellationToken ct = default)
    {
        user.Demand(Permissions.Attendance.Reports);
        var first = new DateOnly(month.Year, month.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        await using var db = dbFactory.Create();
        var settings = await AttendanceQueries.SettingsAsync(db, ct);
        var holidays = await AttendanceQueries.HolidaysAsync(db, first, last, ct);
        var records = await db.StudentAttendance.AsNoTracking().Where(a => a.StudentId == studentId && a.Date >= first && a.Date <= last)
            .ToDictionaryAsync(a => a.Date, ct);
        return Enumerable.Range(0, last.Day).Select(i =>
        {
            var d = first.AddDays(i);
            var r = records.GetValueOrDefault(d);
            return new StudentDayAttendance(d, r?.Status, AttendanceRules.KindOf(d, settings.WeeklyOff, holidays), holidays.GetValueOrDefault(d), r?.Remarks);
        }).ToList();
    }
}
