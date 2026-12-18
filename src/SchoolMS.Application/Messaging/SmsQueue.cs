using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Domain.Messaging;

namespace SchoolMS.Application.Messaging;

/// <summary>Helpers for putting messages into the outbox. Callers save the context.</summary>
public static class SmsQueue
{
    public static SmsOutbox Message(string mobile, string body, SmsPurpose purpose, DateTime now, Guid? studentId = null, string? dedupeKey = null) => new()
    {
        To = mobile, Body = body, Purpose = purpose, StudentId = studentId, DedupeKey = dedupeKey,
        Status = SmsStatus.Pending, NextAttemptAt = now,
    };

    public static Dictionary<string, string?> SchoolValues(ICurrentSchool school) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["SchoolName"] = school.School?.Name,
        ["SchoolPhone"] = school.School?.Phone,
    };

    public static string FormatDate(DateOnly date) => date.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture);

    public static Task<SmsTemplate?> TemplateAsync(IAppDbContext db, SmsPurpose purpose, CancellationToken ct) =>
        db.SmsTemplates.AsNoTracking().Where(t => t.Purpose == purpose && t.IsActive).OrderBy(t => t.CreatedAt).FirstOrDefaultAsync(ct);

    public static string AbsentKey(Guid studentId, DateOnly date) => $"absent:{studentId:N}:{date:yyyy-MM-dd}";

    public static readonly (string Name, SmsPurpose Purpose, string Body)[] DefaultTemplates =
    [
        ("Absent alert", SmsPurpose.AbsentAlert,
            "Dear Parent, {StudentName} ({Class}) is absent from school today, {Date}. Please contact the school if you were not aware. {SchoolName}"),
        ("Fee reminder", SmsPurpose.FeeReminder,
            "Dear Parent, fee of {Amount} for {StudentName} ({Class}) is outstanding. Please pay by {DueDate} to avoid a late fine. {SchoolName}"),
        ("School closed", SmsPurpose.General,
            "Dear Parent, the school will remain closed on {Date}. Classes resume the next working day. {SchoolName}"),
        ("Parent-teacher meeting", SmsPurpose.General,
            "Dear Parent, a parent-teacher meeting for {Class} is on {Date}. Please attend with {StudentName}'s diary. {SchoolName}"),
    ];

    /// <summary>Adds the standard templates the first time SMS is used.</summary>
    public static async Task EnsureDefaultTemplatesAsync(IAppDbContext db, CancellationToken ct)
    {
        if (await db.SmsTemplates.IgnoreQueryFilters([Common.QueryFilters.SoftDelete]).AnyAsync(ct)) return;
        foreach (var t in DefaultTemplates) db.SmsTemplates.Add(new SmsTemplate { Name = t.Name, Purpose = t.Purpose, Body = t.Body });
        await db.SaveChangesAsync(ct);
    }
}
