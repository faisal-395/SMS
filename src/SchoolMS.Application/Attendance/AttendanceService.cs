using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Academics;
using SchoolMS.Application.Common;
using SchoolMS.Application.Messaging;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Messaging;

namespace SchoolMS.Application.Attendance;

/// <summary>Daily attendance marking. Teachers only see their own sections.</summary>
public sealed class AttendanceService(IAppDbContextFactory dbFactory, ICurrentUser user, ICurrentSchool school, AccessScope scope, IClock clock, SchoolMS.Licensing.ILicenseService license)
{
    /// <summary>Sections the user may mark for the session that contains <paramref name="date"/>. Null = all.</summary>
    public async Task<HashSet<Guid>?> AllowedSectionsAsync(DateOnly date, CancellationToken ct = default)
    {
        if (!scope.IsRestricted) return null;
        await using var db = dbFactory.Create();
        var session = await db.AcademicSessions.AsNoTracking().Where(s => s.StartDate <= date && s.EndDate >= date)
            .OrderByDescending(s => s.IsActive).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        return session is { } id ? await scope.AllowedSectionIdsAsync(id, ct) : [];
    }

    public async Task<AttendanceSheet> GetSheetAsync(Guid sectionId, DateOnly date, CancellationToken ct = default)
    {
        user.Demand(Permissions.Attendance.Mark);
        await using var db = dbFactory.Create();
        var session = await AttendanceQueries.SessionForAsync(db, date, ct);
        await scope.EnsureSectionAsync(session.Id, sectionId, ct);
        var settings = await AttendanceQueries.SettingsAsync(db, ct);
        var holidays = await AttendanceQueries.HolidaysAsync(db, date, date, ct);
        var label = await AttendanceQueries.SectionLabelAsync(db, sectionId, ct);

        var records = await db.StudentAttendance.AsNoTracking().Where(a => a.Date == date && a.SectionId == sectionId).ToListAsync(ct);
        var recordIds = records.Select(r => r.StudentId).ToList();
        var students = await db.Students.AsNoTracking()
            .Where(s => AttendanceQueries.SheetEnrollments(db, session.Id, sectionId, date).Any(e => e.StudentId == s.Id) || recordIds.Contains(s.Id))
            .Select(s => new
            {
                s.Id, s.AdmissionNo, s.FullName, s.FatherName, HasPhoto = s.PhotoPath != null,
                RollNo = s.Enrollments.Where(e => e.SessionId == session.Id).Select(e => e.RollNo).FirstOrDefault(),
            })
            .ToListAsync(ct);

        var byStudent = records.ToDictionary(r => r.StudentId);
        var rows = students
            .OrderBy(s => int.TryParse(s.RollNo, out var n) ? n : int.MaxValue).ThenBy(s => s.RollNo).ThenBy(s => s.FullName)
            .Select(s => byStudent.TryGetValue(s.Id, out var r)
                ? new AttendanceSheetRow(s.Id, s.RollNo, s.AdmissionNo, s.FullName, s.FatherName, s.HasPhoto, r.Status, r.Remarks, true)
                : new AttendanceSheetRow(s.Id, s.RollNo, s.AdmissionNo, s.FullName, s.FatherName, s.HasPhoto, AttendanceStatus.Present, null, false))
            .ToList();

        var latest = records.OrderByDescending(r => r.UpdatedAt ?? r.CreatedAt).FirstOrDefault();
        var today = clock.Today;
        return new AttendanceSheet(
            session.Id, sectionId, label, date,
            AttendanceRules.KindOf(date, settings.WeeklyOff, holidays), holidays.GetValueOrDefault(date),
            IsFuture: date > today,
            IsLocked: AttendanceRules.IsLocked(date, today, settings.EditDaysBack) && !user.HasPermission(Permissions.Attendance.EditLocked),
            settings.EditDaysBack, records.Count > 0,
            latest?.UpdatedBy ?? latest?.CreatedBy, latest is null ? null : latest.UpdatedAt ?? latest.CreatedAt,
            rows);
    }

    public async Task<AttendanceSaveResult> SaveAsync(SaveAttendanceRequest request, CancellationToken ct = default)
    {
        user.Demand(Permissions.Attendance.Mark);
        var sheet = await GetSheetAsync(request.SectionId, request.Date, ct);
        if (sheet.IsFuture) throw new BusinessRuleException("Attendance cannot be marked for a future date.");
        if (sheet.DayKind == DayKind.Holiday) throw new BusinessRuleException($"{request.Date:dd MMM yyyy} is a holiday ({sheet.HolidayTitle}).");
        if (sheet.IsLocked)
            throw new BusinessRuleException($"Attendance older than {sheet.EditDaysBack} day(s) can only be changed by an administrator.");

        var allowed = sheet.Rows.Select(r => r.StudentId).ToHashSet();
        var entries = request.Entries.GroupBy(e => e.StudentId).Select(g => g.Last()).ToList();
        if (entries.Count == 0) throw new BusinessRuleException("There are no students to mark.");
        if (entries.Any(e => !allowed.Contains(e.StudentId))) throw new BusinessRuleException("Some students are not in this section.");

        await using var db = dbFactory.Create();
        var existing = await db.StudentAttendance.Where(a => a.Date == request.Date && entries.Select(e => e.StudentId).Contains(a.StudentId))
            .ToDictionaryAsync(a => a.StudentId, ct);
        var newlyAbsent = new List<Guid>();
        var noLongerAbsent = new List<Guid>();
        foreach (var e in entries)
        {
            if (existing.TryGetValue(e.StudentId, out var record))
            {
                if (record.Status != AttendanceStatus.Absent && e.Status == AttendanceStatus.Absent) newlyAbsent.Add(e.StudentId);
                if (record.Status == AttendanceStatus.Absent && e.Status != AttendanceStatus.Absent) noLongerAbsent.Add(e.StudentId);
                record.Status = e.Status;
                record.Remarks = e.Remarks.Clean();
                record.SectionId = request.SectionId;
            }
            else
            {
                db.StudentAttendance.Add(new StudentAttendance
                {
                    StudentId = e.StudentId, SessionId = sheet.SessionId, SectionId = request.SectionId,
                    Date = request.Date, Status = e.Status, Remarks = e.Remarks.Clean(),
                });
                if (e.Status == AttendanceStatus.Absent) newlyAbsent.Add(e.StudentId);
            }
        }

        var queued = 0;
        var settings = await AttendanceQueries.SettingsAsync(db, ct);
        if (settings.AbsentSms && request.Date == clock.Today && license.HasModule(SchoolMS.Licensing.LicenseModules.Sms))
        {
            queued = await QueueAbsentAlertsAsync(db, request.Date, sheet.SectionLabel, newlyAbsent, ct);
            await CancelAbsentAlertsAsync(db, request.Date, noLongerAbsent, ct);
        }
        await db.SaveChangesAsync(ct);
        return new AttendanceSaveResult(AttendanceCounts.From(entries.Select(e => e.Status)), queued);
    }

    private async Task<int> QueueAbsentAlertsAsync(IAppDbContext db, DateOnly date, string classLabel, List<Guid> studentIds, CancellationToken ct)
    {
        if (studentIds.Count == 0) return 0;
        await SmsQueue.EnsureDefaultTemplatesAsync(db, ct);
        var template = await SmsQueue.TemplateAsync(db, SmsPurpose.AbsentAlert, ct);
        if (template is null) return 0;

        var keys = studentIds.Select(id => SmsQueue.AbsentKey(id, date)).ToList();
        var already = (await db.SmsOutbox.Where(m => m.DedupeKey != null && keys.Contains(m.DedupeKey)).ToListAsync(ct))
            .ToDictionary(m => m.DedupeKey!);
        var students = await db.Students.AsNoTracking().Where(s => studentIds.Contains(s.Id))
            .Select(s => new { s.Id, s.FullName, s.FatherName, s.AdmissionNo, s.Guardian!.Mobile }).ToListAsync(ct);

        var count = 0;
        foreach (var s in students)
        {
            var key = SmsQueue.AbsentKey(s.Id, date);
            if (already.TryGetValue(key, out var old))
            {
                // Marked absent again after being corrected: revive the cancelled alert.
                if (old.Status == SmsStatus.Cancelled) { old.Status = SmsStatus.Pending; old.NextAttemptAt = clock.UtcNow; count++; }
                continue;
            }
            if (SmsText.Mobile(s.Mobile) is not { } mobile) continue;
            var values = SmsQueue.SchoolValues(school);
            values["StudentName"] = s.FullName;
            values["FatherName"] = s.FatherName;
            values["AdmissionNo"] = s.AdmissionNo;
            values["Class"] = classLabel;
            values["Date"] = SmsQueue.FormatDate(date);
            values["Status"] = "Absent";
            db.SmsOutbox.Add(SmsQueue.Message(mobile, SmsText.Render(template.Body, values), SmsPurpose.AbsentAlert, clock.UtcNow, s.Id, key));
            count++;
        }
        return count;
    }

    /// <summary>A student marked present after all: withdraw the alert if it has not gone out yet.</summary>
    private static async Task CancelAbsentAlertsAsync(IAppDbContext db, DateOnly date, List<Guid> studentIds, CancellationToken ct)
    {
        if (studentIds.Count == 0) return;
        var keys = studentIds.Select(id => SmsQueue.AbsentKey(id, date)).ToList();
        var pending = await db.SmsOutbox.Where(m => m.DedupeKey != null && keys.Contains(m.DedupeKey) && m.Status == SmsStatus.Pending).ToListAsync(ct);
        foreach (var m in pending) m.Status = SmsStatus.Cancelled;
    }
}
