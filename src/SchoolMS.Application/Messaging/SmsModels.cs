using FluentValidation;
using SchoolMS.Domain.Messaging;

namespace SchoolMS.Application.Messaging;

public sealed class SmsTemplateModel
{
    public Guid? Id { get; set; }
    public string Name { get; set; } = "";
    public SmsPurpose Purpose { get; set; } = SmsPurpose.General;
    public string Body { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

public sealed class SmsTemplateValidator : AbstractValidator<SmsTemplateModel>
{
    public SmsTemplateValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Body).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.Body).Must(b => SmsText.UnknownPlaceholders(b).Count == 0)
            .WithMessage(x => $"Unknown placeholder(s): {string.Join(", ", SmsText.UnknownPlaceholders(x.Body).Select(p => "{" + p + "}"))}.");
    }
}

public sealed record SmsTemplateRow(Guid Id, string Name, SmsPurpose Purpose, string Body, bool IsActive);

public sealed class SmsSettingsModel
{
    public SmsProvider Provider { get; set; }
    public string? UrlTemplate { get; set; }
    public string? PostBodyTemplate { get; set; }
    public string? SenderId { get; set; }
    public bool InternationalFormat { get; set; } = true;
    public string? SuccessMarker { get; set; }
    public int MaxAttempts { get; set; } = 3;
}

public sealed class SmsSettingsValidator : AbstractValidator<SmsSettingsModel>
{
    public SmsSettingsValidator()
    {
        RuleFor(x => x.MaxAttempts).InclusiveBetween(1, 10);
        RuleFor(x => x.SenderId).MaximumLength(30);
        When(x => x.Provider == SmsProvider.Http, () =>
        {
            RuleFor(x => x.UrlTemplate).NotEmpty().MaximumLength(1000)
                .Must(u => Uri.TryCreate(u?.Replace("{", "").Replace("}", ""), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
                .WithMessage("Enter the provider's full http(s) URL.");
            RuleFor(x => x).Must(x => Contains(x, "{to}") && Contains(x, "{message}"))
                .WithMessage("The URL or POST body must contain {to} and {message}.").WithName("UrlTemplate");
        });
    }

    private static bool Contains(SmsSettingsModel x, string p) =>
        (x.UrlTemplate?.Contains(p, StringComparison.OrdinalIgnoreCase) ?? false) || (x.PostBodyTemplate?.Contains(p, StringComparison.OrdinalIgnoreCase) ?? false);
}

public sealed record OutboxFilter(SmsStatus? Status = null, SmsPurpose? Purpose = null, string? Search = null);

public sealed record OutboxRow(
    Guid Id, string To, string Body, SmsPurpose Purpose, SmsStatus Status, string? StudentName,
    int Attempts, DateTime CreatedAt, string? CreatedBy, DateTime? SentAt, DateTime NextAttemptAt, string? LastError);

public sealed record OutboxStats(int Pending, int SentToday, int Failed, bool GatewayConfigured, DateTime? LastSentAt, string? LastError);

public enum SmsAudience { School, Class, Section, Students }

public sealed class BulkSmsRequest
{
    public SmsAudience Audience { get; set; } = SmsAudience.School;
    public Guid? ClassId { get; set; }
    public Guid? SectionId { get; set; }
    public List<Guid> StudentIds { get; set; } = [];
    public string Body { get; set; } = "";
    /// <summary>Value for {Date}.</summary>
    public DateOnly? Date { get; set; }
    /// <summary>Send one message per family (to the eldest child's guardian).</summary>
    public bool OnePerFamily { get; set; } = true;
}

public sealed record FeeReminderRequest(IReadOnlyList<Guid> StudentIds, string Body, DateOnly PayBy);

public sealed record SmsRecipient(Guid StudentId, string StudentName, string Mobile, string Text);

public sealed record SmsPreview(IReadOnlyList<SmsRecipient> Recipients, int SkippedNoMobile, int Duplicates)
{
    public int Parts => Recipients.Sum(r => SmsText.Measure(r.Text).Parts);
}

public sealed record QueueResult(int Queued, int SkippedNoMobile);

public sealed record DispatchResult(int Sent, int Rejected, int Deferred, int Expired, bool NotConfigured)
{
    public bool DidWork => Sent + Rejected + Deferred + Expired > 0;
}
