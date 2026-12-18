using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Attendance;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Payroll;

namespace SchoolMS.Application.Payroll;

/// <summary>Daily staff attendance (same statuses and holiday rules as students) and the monthly register.</summary>
public sealed class StaffAttendanceService(IAppDbContextFactory dbFactory, ICurrentUser user, IClock clock, IExcelService excel)
{
    public async Task<StaffAttendanceSheet> SheetAsync(DateOnly date, CancellationToken ct = default)
    {
        user.Demand(Permissions.Staff.Attendance);
        await using var db = dbFactory.Create();
        var settings = await AttendanceQueries.SettingsAsync(db, ct);
        var holidays = await AttendanceQueries.HolidaysAsync(db, date, date, ct);
        var records = await db.StaffAttendance.AsNoTracking().Where(a => a.Date == date).ToDictionaryAsync(a => a.StaffId, ct);
        var staff = await db.Staff.AsNoTracking()
            .Where(s => (StaffStatuses.OnRoll.Contains(s.Status) && s.JoinDate <= date) || records.Keys.Contains(s.Id))
            .OrderBy(s => s.EmployeeNo).Select(s => new { s.Id, s.EmployeeNo, s.FullName, s.Designation }).ToListAsync(ct);
        var rows = staff.Select(s => records.TryGetValue(s.Id, out var r)
            ? new StaffSheetRow(s.Id, s.EmployeeNo, s.FullName, s.Designation, r.Status, r.Remarks, true)
            : new StaffSheetRow(s.Id, s.EmployeeNo, s.FullName, s.Designation, AttendanceStatus.Present, null, false)).ToList();
        var kind = AttendanceRules.KindOf(date, settings.WeeklyOff, holidays);
        return new StaffAttendanceSheet(date, kind, holidays.GetValueOrDefault(date), records.Count > 0, rows);
    }

    public async Task<AttendanceCounts> SaveAsync(DateOnly date, IReadOnlyList<StaffAttendanceEntry> entries, CancellationToken ct = default)
    {
        user.Demand(Permissions.Staff.Attendance);
        if (date > clock.Today) throw new BusinessRuleException("Attendance cannot be marked for a future date.");
        await using var db = dbFactory.Create();
        var holidays = await AttendanceQueries.HolidaysAsync(db, date, date, ct);
        if (holidays.TryGetValue(date, out var title)) throw new BusinessRuleException($"{date:dd MMM yyyy} is a holiday ({title}).");
        await EnsureMonthOpenAsync(db, date, entries.Select(e => e.StaffId).ToList(), ct);
        if (entries.Any(e => e.Remarks?.Length > 200)) throw new BusinessRuleException("Remarks can be at most 200 characters.");

        var ids = entries.Select(e => e.StaffId).ToList();
        var known = await db.Staff.AsNoTracking().Where(s => ids.Contains(s.Id)).Select(s => s.Id).ToListAsync(ct);
        if (known.Count != ids.Distinct().Count()) throw new BusinessRuleException("Some staff members were not found.");
        var existing = await db.StaffAttendance.Where(a => a.Date == date && ids.Contains(a.StaffId)).ToDictionaryAsync(a => a.StaffId, ct);
        foreach (var e in entries)
        {
            if (existing.TryGetValue(e.StaffId, out var row))
            {
                row.Status = e.Status;
                row.Remarks = e.Remarks.Clean();
            }
            else
            {
                db.StaffAttendance.Add(new StaffAttendance { StaffId = e.StaffId, Date = date, Status = e.Status, Remarks = e.Remarks.Clean() });
            }
        }
        await db.SaveChangesAsync(ct);
        return AttendanceCounts.From(entries.Select(e => e.Status));
    }

    /// <summary>Once a salary slip is finalized, that month's attendance for the person is frozen.</summary>
    private static async Task EnsureMonthOpenAsync(IAppDbContext db, DateOnly date, List<Guid> staffIds, CancellationToken ct)
    {
        var month = PayrollCalculator.MonthStart(date);
        var locked = await db.SalarySlips.AsNoTracking()
            .Where(s => s.Month == month && staffIds.Contains(s.StaffId) && s.Status != SalarySlipStatus.Draft)
            .Select(s => s.Staff!.FullName).ToListAsync(ct);
        if (locked.Count > 0)
            throw new BusinessRuleException($"Salary for {month:MMMM yyyy} is already finalized for {string.Join(", ", locked.Take(3))}{(locked.Count > 3 ? "…" : "")}, so attendance for that month cannot change.");
    }

    public async Task<StaffRegister> RegisterAsync(DateOnly month, CancellationToken ct = default)
    {
        user.Demand(Permissions.Staff.View);
        month = PayrollCalculator.MonthStart(month);
        var end = month.AddMonths(1).AddDays(-1);
        await using var db = dbFactory.Create();
        var settings = await AttendanceQueries.SettingsAsync(db, ct);
        var holidays = await AttendanceQueries.HolidaysAsync(db, month, end, ct);
        var records = await db.StaffAttendance.AsNoTracking().Where(a => a.Date >= month && a.Date <= end)
            .Select(a => new { a.StaffId, a.Date, a.Status }).ToListAsync(ct);
        var withRecords = records.Select(r => r.StaffId).Distinct().ToList();
        var staff = await db.Staff.AsNoTracking()
            .Where(s => (StaffStatuses.OnRoll.Contains(s.Status) && s.JoinDate <= end) || withRecords.Contains(s.Id))
            .OrderBy(s => s.EmployeeNo).Select(s => new { s.Id, s.EmployeeNo, s.FullName, s.Designation }).ToListAsync(ct);

        var dates = Enumerable.Range(0, end.Day).Select(i => month.AddDays(i)).ToList();
        var byStaff = records.ToLookup(r => r.StaffId);
        var days = dates.Select(d => new RegisterDay(d, AttendanceRules.KindOf(d, settings.WeeklyOff, holidays), holidays.GetValueOrDefault(d),
            records.Count(r => r.Date == d && r.Status is AttendanceStatus.Present or AttendanceStatus.Late), records.Count(r => r.Date == d))).ToList();
        var rows = staff.Select(s =>
        {
            var mine = byStaff[s.Id].Where(r => !holidays.ContainsKey(r.Date)).ToDictionary(r => r.Date, r => r.Status);
            var cells = dates.Select(d => mine.TryGetValue(d, out var st) ? st : (AttendanceStatus?)null).ToList();
            return new StaffRegisterRow(s.Id, s.EmployeeNo, s.FullName, s.Designation, cells, AttendanceCounts.From(mine.Values));
        }).ToList();
        return new StaffRegister(month, days, rows);
    }

    public async Task<byte[]> RegisterExcelAsync(DateOnly month, CancellationToken ct = default)
    {
        var r = await RegisterAsync(month, ct);
        var headers = new List<string> { "Emp. no", "Name", "Designation" };
        headers.AddRange(r.Days.Select(d => d.Date.Day.ToString()));
        headers.AddRange(["P", "A", "L", "Lv"]);
        var rows = r.Rows.Select(x =>
        {
            var row = new List<object?> { x.EmployeeNo, x.Name, x.Designation };
            row.AddRange(x.Cells.Select((c, i) => (object?)(c is { } s ? AttendanceRules.Code(s) : r.Days[i].Kind == DayKind.School ? null : "-")));
            row.AddRange([x.Counts.Present, x.Counts.Absent, x.Counts.Late, x.Counts.Leave]);
            return (IReadOnlyList<object?>)row;
        });
        return excel.Write(new ExcelSheet("Staff register", headers, rows, Title: $"Staff attendance register {r.Month:MMMM yyyy}"));
    }
}
