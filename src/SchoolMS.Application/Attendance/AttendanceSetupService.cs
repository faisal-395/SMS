using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Attendance;

namespace SchoolMS.Application.Attendance;

/// <summary>Holiday calendar and attendance settings.</summary>
public sealed class AttendanceSetupService(
    IAppDbContextFactory dbFactory, ICurrentUser user,
    IValidator<HolidayModel> holidayValidator, IValidator<AttendanceSettingsModel> settingsValidator)
{
    public async Task<IReadOnlyList<HolidayRow>> HolidaysAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.Holidays.AsNoTracking().Where(h => h.FromDate <= to && h.ToDate >= from).OrderBy(h => h.FromDate)
            .Select(h => new HolidayRow(h.Id, h.Title, h.FromDate, h.ToDate)).ToListAsync(ct);
    }

    public async Task<Guid> SaveHolidayAsync(HolidayModel m, CancellationToken ct = default)
    {
        user.Demand(Permissions.Attendance.Holidays);
        await holidayValidator.ValidateAndThrowAsync(m, ct);
        await using var db = dbFactory.Create();
        var from = m.FromDate!.Value;
        var to = m.ToDate!.Value;
        if (await db.Holidays.AnyAsync(h => h.Id != m.Id && h.FromDate <= to && h.ToDate >= from, ct))
            throw new BusinessRuleException("These dates overlap another holiday.");

        var h = m.Id is { } id
            ? await db.Holidays.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Holiday")
            : db.Holidays.Add(new Holiday()).Entity;
        h.Title = m.Title.Trim();
        h.FromDate = from;
        h.ToDate = to;
        await db.SaveChangesAsync(ct);
        return h.Id;
    }

    public async Task DeleteHolidayAsync(Guid id, CancellationToken ct = default)
    {
        user.Demand(Permissions.Attendance.Holidays);
        await using var db = dbFactory.Create();
        var h = await db.Holidays.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Holiday");
        h.IsDeleted = true;
        await db.SaveChangesAsync(ct);
    }

    public async Task<AttendanceSettingsModel> GetSettingsAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var s = await AttendanceQueries.SettingsAsync(db, ct);
        return new AttendanceSettingsModel { EditDaysBack = s.EditDaysBack, WeeklyOff = [.. s.WeeklyOff], AbsentSms = s.AbsentSms };
    }

    public async Task SaveSettingsAsync(AttendanceSettingsModel m, CancellationToken ct = default)
    {
        user.Demand(Permissions.Attendance.Holidays);
        await settingsValidator.ValidateAndThrowAsync(m, ct);
        await using var db = dbFactory.Create();
        var s = await db.AttendanceSettings.FirstOrDefaultAsync(ct) ?? db.AttendanceSettings.Add(new AttendanceSettings()).Entity;
        s.EditDaysBack = m.EditDaysBack;
        s.WeeklyOffDays = string.Join(",", m.WeeklyOff.Select(d => (int)d).Order());
        s.AbsentSms = m.AbsentSms;
        await db.SaveChangesAsync(ct);
    }
}
