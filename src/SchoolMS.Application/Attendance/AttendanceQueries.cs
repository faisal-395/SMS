using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Attendance;

internal static class AttendanceQueries
{
    public static async Task<AttendanceSettings> SettingsAsync(IAppDbContext db, CancellationToken ct) =>
        await db.AttendanceSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AttendanceSettings();

    public static async Task<Dictionary<DateOnly, string>> HolidaysAsync(IAppDbContext db, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var list = await db.Holidays.AsNoTracking().Where(h => h.FromDate <= to && h.ToDate >= from)
            .OrderBy(h => h.FromDate).Select(h => new { h.FromDate, h.ToDate, h.Title }).ToListAsync(ct);
        return AttendanceRules.ExpandHolidays(list.Select(h => (h.FromDate, h.ToDate, h.Title)), from, to);
    }

    /// <summary>The academic session a date falls in (the active one wins if sessions overlap).</summary>
    public static async Task<AcademicSession> SessionForAsync(IAppDbContext db, DateOnly date, CancellationToken ct) =>
        await db.AcademicSessions.AsNoTracking().Where(s => s.StartDate <= date && s.EndDate >= date)
            .OrderByDescending(s => s.IsActive).ThenByDescending(s => s.StartDate).FirstOrDefaultAsync(ct)
        ?? throw new BusinessRuleException($"{date:dd MMM yyyy} is not inside any academic session.");

    /// <summary>
    /// Students who belong on a section's sheet for a date: enrolled in the section that session,
    /// admitted on or before the date, and not withdrawn before it.
    /// </summary>
    public static IQueryable<Enrollment> SheetEnrollments(IAppDbContext db, Guid sessionId, Guid sectionId, DateOnly date) =>
        db.Enrollments.Where(e => e.SessionId == sessionId && e.SectionId == sectionId
            && e.Student!.AdmissionDate <= date
            && (e.Student.Status == StudentStatus.Active
                || (e.Student.Status == StudentStatus.Withdrawn && db.Withdrawals.Any(w => w.StudentId == e.StudentId && w.WithdrawalDate > date))));

    public static async Task<string> SectionLabelAsync(IAppDbContext db, Guid sectionId, CancellationToken ct) =>
        await db.Sections.Where(s => s.Id == sectionId).Select(s => s.Class!.Name + " - " + s.Name).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Section");
}
