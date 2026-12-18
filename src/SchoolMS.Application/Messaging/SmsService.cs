using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Fees;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Messaging;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Messaging;

/// <summary>SMS templates, settings, bulk messages, fee reminders and the outbox.</summary>
public sealed class SmsService(
    IAppDbContextFactory dbFactory, ICurrentUser user, ICurrentSchool school, IClock clock,
    FeeReportService feeReports, IEnumerable<ISmsGateway> gateways,
    IValidator<SmsTemplateModel> templateValidator, IValidator<SmsSettingsModel> settingsValidator)
{
    // ---- Templates ----

    public async Task<IReadOnlyList<SmsTemplateRow>> TemplatesAsync(SmsPurpose? purpose = null, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        await SmsQueue.EnsureDefaultTemplatesAsync(db, ct);
        return await db.SmsTemplates.AsNoTracking().Where(t => purpose == null || t.Purpose == purpose)
            .OrderBy(t => t.Purpose).ThenBy(t => t.Name)
            .Select(t => new SmsTemplateRow(t.Id, t.Name, t.Purpose, t.Body, t.IsActive)).ToListAsync(ct);
    }

    public async Task<Guid> SaveTemplateAsync(SmsTemplateModel m, CancellationToken ct = default)
    {
        user.Demand(Permissions.Sms.Manage);
        await templateValidator.ValidateAndThrowAsync(m, ct);
        await using var db = dbFactory.Create();
        var name = m.Name.Trim();
        if (await db.SmsTemplates.AnyAsync(t => t.Id != m.Id && t.Name.ToLower() == name.ToLower(), ct))
            throw new BusinessRuleException($"A template called '{name}' already exists.");
        var t = m.Id is { } id
            ? await db.SmsTemplates.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Template")
            : db.SmsTemplates.Add(new SmsTemplate()).Entity;
        t.Name = name;
        t.Purpose = m.Purpose;
        t.Body = m.Body.Trim();
        t.IsActive = m.IsActive;
        await db.SaveChangesAsync(ct);
        return t.Id;
    }

    public async Task DeleteTemplateAsync(Guid id, CancellationToken ct = default)
    {
        user.Demand(Permissions.Sms.Manage);
        await using var db = dbFactory.Create();
        var t = await db.SmsTemplates.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Template");
        t.IsDeleted = true;
        await db.SaveChangesAsync(ct);
    }

    // ---- Settings ----

    public async Task<SmsSettingsModel> GetSettingsAsync(CancellationToken ct = default)
    {
        user.Demand(Permissions.Sms.Manage);
        await using var db = dbFactory.Create();
        var s = await db.SmsSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new SmsSettings();
        return new SmsSettingsModel
        {
            Provider = s.Provider, UrlTemplate = s.UrlTemplate, PostBodyTemplate = s.PostBodyTemplate, SenderId = s.SenderId,
            InternationalFormat = s.InternationalFormat, SuccessMarker = s.SuccessMarker, MaxAttempts = s.MaxAttempts,
        };
    }

    public async Task SaveSettingsAsync(SmsSettingsModel m, CancellationToken ct = default)
    {
        user.Demand(Permissions.Sms.Manage);
        await settingsValidator.ValidateAndThrowAsync(m, ct);
        await using var db = dbFactory.Create();
        var s = await db.SmsSettings.FirstOrDefaultAsync(ct) ?? db.SmsSettings.Add(new SmsSettings()).Entity;
        Apply(s, m);
        if (m.Provider != SmsProvider.None)
        {
            // A provider was just set up or changed: try waiting messages straight away.
            var now = clock.UtcNow;
            foreach (var pending in await db.SmsOutbox.Where(x => x.Status == SmsStatus.Pending && x.NextAttemptAt > now).ToListAsync(ct))
                pending.NextAttemptAt = now;
        }
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(SmsSettings s, SmsSettingsModel m)
    {
        s.Provider = m.Provider;
        s.UrlTemplate = m.UrlTemplate.Clean();
        s.PostBodyTemplate = m.PostBodyTemplate.Clean();
        s.SenderId = m.SenderId.Clean();
        s.InternationalFormat = m.InternationalFormat;
        s.SuccessMarker = m.SuccessMarker.Clean();
        s.MaxAttempts = m.MaxAttempts;
    }

    /// <summary>Sends one message straight away (not through the outbox) to check the settings being edited.</summary>
    public async Task<SmsSendResult> SendTestAsync(SmsSettingsModel m, string mobile, CancellationToken ct = default)
    {
        user.Demand(Permissions.Sms.Manage);
        await settingsValidator.ValidateAndThrowAsync(m, ct);
        var to = SmsText.Mobile(mobile) ?? throw new BusinessRuleException("Enter a valid mobile number, e.g. 0300-1234567.");
        var settings = new SmsSettings();
        Apply(settings, m);
        var gateway = gateways.FirstOrDefault(g => g.Provider == settings.Provider);
        if (gateway is null) return new SmsSendResult(SmsSendOutcome.NotConfigured, "No SMS provider is selected.");
        return await gateway.SendAsync(to, $"Test message from {school.School?.Name ?? "SchoolMS"}.", settings, ct);
    }

    // ---- Bulk messages ----

    public async Task<SmsPreview> PreviewBulkAsync(BulkSmsRequest r, CancellationToken ct = default)
    {
        user.Demand(Permissions.Sms.Send);
        if (string.IsNullOrWhiteSpace(r.Body)) throw new BusinessRuleException("Write a message first.");
        var unknown = SmsText.UnknownPlaceholders(r.Body);
        if (unknown.Count > 0) throw new BusinessRuleException($"Unknown placeholder(s): {string.Join(", ", unknown.Select(p => "{" + p + "}"))}.");

        await using var db = dbFactory.Create();
        var today = clock.Today;
        var sessionId = await db.AcademicSessions.Where(s => s.StartDate <= today && s.EndDate >= today).OrderByDescending(s => s.IsActive)
            .Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct)
            ?? await db.AcademicSessions.Where(s => s.IsActive).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct)
            ?? throw new BusinessRuleException("No academic session has been set up.");

        var q = db.Enrollments.AsNoTracking().Where(e => e.SessionId == sessionId && e.Student!.Status == StudentStatus.Active);
        switch (r.Audience)
        {
            case SmsAudience.Class:
                var classId = r.ClassId ?? throw new BusinessRuleException("Choose a class.");
                q = q.Where(e => e.Section!.ClassId == classId);
                break;
            case SmsAudience.Section:
                var sectionId = r.SectionId ?? throw new BusinessRuleException("Choose a section.");
                q = q.Where(e => e.SectionId == sectionId);
                break;
            case SmsAudience.Students:
                if (r.StudentIds.Count == 0) throw new BusinessRuleException("Choose at least one student.");
                var ids = r.StudentIds.ToList();
                q = q.Where(e => ids.Contains(e.StudentId));
                break;
        }
        var students = await q.Select(e => new
        {
            e.StudentId, e.Student!.FullName, e.Student.FatherName, e.Student.AdmissionNo, e.Student.FamilyId, e.Student.DateOfBirth,
            e.Student.Guardian!.Mobile, Label = e.Section!.Class!.Name + " - " + e.Section.Name, Order = e.Section.Class.DisplayOrder,
        }).ToListAsync(ct);

        // One per family: keep the eldest child (highest class, then oldest).
        var chosen = r.OnePerFamily
            ? students.GroupBy(s => s.FamilyId).Select(g => g.OrderByDescending(s => s.Order).ThenBy(s => s.DateOfBirth ?? DateOnly.MaxValue).First()).ToList()
            : students;

        var date = SmsQueue.FormatDate(r.Date ?? today);
        var recipients = new List<SmsRecipient>();
        var seen = new HashSet<(string, string)>();
        int noMobile = 0, duplicates = 0;
        foreach (var s in chosen.OrderBy(s => s.Order).ThenBy(s => s.Label).ThenBy(s => s.FullName))
        {
            if (SmsText.Mobile(s.Mobile) is not { } mobile) { noMobile++; continue; }
            var values = SmsQueue.SchoolValues(school);
            values["StudentName"] = s.FullName;
            values["FatherName"] = s.FatherName;
            values["AdmissionNo"] = s.AdmissionNo;
            values["Class"] = s.Label;
            values["Date"] = date;
            var text = SmsText.Render(r.Body, values);
            if (!seen.Add((mobile, text))) { duplicates++; continue; }
            recipients.Add(new SmsRecipient(s.StudentId, s.FullName, mobile, text));
        }
        return new SmsPreview(recipients, noMobile, duplicates);
    }

    public async Task<QueueResult> QueueBulkAsync(BulkSmsRequest r, CancellationToken ct = default)
    {
        var preview = await PreviewBulkAsync(r, ct);
        await QueueAsync(preview, SmsPurpose.General, ct);
        return new QueueResult(preview.Recipients.Count, preview.SkippedNoMobile);
    }

    // ---- Fee reminders ----

    public async Task<SmsPreview> PreviewFeeRemindersAsync(FeeReminderRequest r, CancellationToken ct = default)
    {
        user.Demand(Permissions.Sms.Send);
        if (string.IsNullOrWhiteSpace(r.Body)) throw new BusinessRuleException("Write a message first.");
        if (r.StudentIds.Count == 0) throw new BusinessRuleException("Choose at least one student.");
        var wanted = r.StudentIds.ToHashSet();
        var defaulters = (await feeReports.DefaultersAsync(new DefaulterFilter(), ct)).Where(d => wanted.Contains(d.StudentId)).ToList();

        var recipients = new List<SmsRecipient>();
        var noMobile = 0;
        foreach (var d in defaulters)
        {
            if (SmsText.Mobile(d.GuardianMobile) is not { } mobile) { noMobile++; continue; }
            var values = SmsQueue.SchoolValues(school);
            values["StudentName"] = d.Name;
            values["FatherName"] = d.FatherName;
            values["AdmissionNo"] = d.AdmissionNo;
            values["Class"] = d.ClassLabel;
            values["Amount"] = Money.Format(d.Outstanding);
            values["Months"] = d.MonthsOverdue.ToString(System.Globalization.CultureInfo.InvariantCulture);
            values["DueDate"] = SmsQueue.FormatDate(r.PayBy);
            values["Date"] = SmsQueue.FormatDate(clock.Today);
            recipients.Add(new SmsRecipient(d.StudentId, d.Name, mobile, SmsText.Render(r.Body, values)));
        }
        return new SmsPreview(recipients, noMobile, 0);
    }

    public async Task<QueueResult> QueueFeeRemindersAsync(FeeReminderRequest r, CancellationToken ct = default)
    {
        var preview = await PreviewFeeRemindersAsync(r, ct);
        await QueueAsync(preview, SmsPurpose.FeeReminder, ct);
        return new QueueResult(preview.Recipients.Count, preview.SkippedNoMobile);
    }

    private async Task QueueAsync(SmsPreview preview, SmsPurpose purpose, CancellationToken ct)
    {
        if (preview.Recipients.Count == 0) throw new BusinessRuleException("Nobody in this selection has a valid mobile number.");
        await using var db = dbFactory.Create();
        foreach (var r in preview.Recipients) db.SmsOutbox.Add(SmsQueue.Message(r.Mobile, r.Text, purpose, clock.UtcNow, r.StudentId));
        await db.SaveChangesAsync(ct);
    }

    // ---- Outbox ----

    public async Task<PagedResult<OutboxRow>> OutboxAsync(OutboxFilter f, PageRequest page, CancellationToken ct = default)
    {
        user.Demand(Permissions.Sms.Send);
        await using var db = dbFactory.Create();
        var q = db.SmsOutbox.AsNoTracking();
        if (f.Status is { } st) q = q.Where(m => m.Status == st);
        if (f.Purpose is { } p) q = q.Where(m => m.Purpose == p);
        if (f.Search.Clean()?.ToLower() is { } term)
        {
            var mobile = SmsText.Mobile(term) ?? "~";
            q = q.Where(m => m.To == mobile || m.Body.ToLower().Contains(term) || (m.Student != null && m.Student.FullName.ToLower().Contains(term)));
        }
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(m => m.CreatedAt).Page(page)
            .Select(m => new OutboxRow(m.Id, m.To, m.Body, m.Purpose, m.Status, m.Student != null ? m.Student.FullName : null,
                m.Attempts, m.CreatedAt, m.CreatedBy, m.SentAt, m.NextAttemptAt, m.LastError))
            .ToListAsync(ct);
        return new PagedResult<OutboxRow>(items, total);
    }

    public async Task<OutboxStats> StatsAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        // Midnight in Pakistan, as UTC.
        var since = clock.UtcNow - clock.ToLocal(clock.UtcNow).TimeOfDay;
        var counts = await db.SmsOutbox.GroupBy(m => m.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var sentToday = await db.SmsOutbox.CountAsync(m => m.Status == SmsStatus.Sent && m.SentAt >= since, ct);
        var lastSent = await db.SmsOutbox.Where(m => m.SentAt != null).MaxAsync(m => m.SentAt, ct);
        var lastError = await db.SmsOutbox.Where(m => m.Status != SmsStatus.Sent && m.LastError != null)
            .OrderByDescending(m => m.UpdatedAt).Select(m => m.LastError).FirstOrDefaultAsync(ct);
        var provider = await db.SmsSettings.Select(s => (SmsProvider?)s.Provider).FirstOrDefaultAsync(ct) ?? SmsProvider.None;
        return new OutboxStats(
            counts.FirstOrDefault(c => c.Key == SmsStatus.Pending)?.Count ?? 0, sentToday,
            counts.FirstOrDefault(c => c.Key == SmsStatus.Failed)?.Count ?? 0,
            provider != SmsProvider.None, lastSent, lastError);
    }

    /// <summary>Puts failed (or pending) messages back at the front of the queue.</summary>
    public async Task<int> RetryAsync(IReadOnlyCollection<Guid>? ids = null, CancellationToken ct = default)
    {
        user.Demand(Permissions.Sms.Send);
        await using var db = dbFactory.Create();
        var q = db.SmsOutbox.Where(m => m.Status == SmsStatus.Failed || m.Status == SmsStatus.Pending);
        if (ids is not null) q = q.Where(m => ids.Contains(m.Id));
        var list = await q.ToListAsync(ct);
        foreach (var m in list)
        {
            m.Status = SmsStatus.Pending;
            m.Attempts = 0;
            m.NextAttemptAt = clock.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        return list.Count;
    }

    public async Task<int> CancelAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        user.Demand(Permissions.Sms.Send);
        await using var db = dbFactory.Create();
        var list = await db.SmsOutbox.Where(m => ids.Contains(m.Id) && (m.Status == SmsStatus.Pending || m.Status == SmsStatus.Failed)).ToListAsync(ct);
        foreach (var m in list) m.Status = SmsStatus.Cancelled;
        await db.SaveChangesAsync(ct);
        return list.Count;
    }
}
