using SchoolMS.Domain.Common;
using SchoolMS.Domain.Students;

namespace SchoolMS.Domain.Messaging;

public enum SmsPurpose { AbsentAlert, FeeReminder, General }

public class SmsTemplate : BaseEntity
{
    public string Name { get; set; } = "";
    public SmsPurpose Purpose { get; set; }
    /// <summary>Text with placeholders such as {StudentName}, {Class}, {Date}, {Amount}, {DueDate}.</summary>
    public string Body { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

public enum SmsStatus { Pending, Sent, Failed, Cancelled }

/// <summary>
/// Outbox: every SMS is queued here first. A background service sends pending messages when a
/// gateway is configured and the internet is reachable, so nothing is lost while offline.
/// </summary>
public class SmsOutbox : BaseEntity
{
    /// <summary>Normalised mobile, e.g. 03001234567.</summary>
    public string To { get; set; } = "";
    public string Body { get; set; } = "";
    public SmsPurpose Purpose { get; set; }
    public Guid? StudentId { get; set; }
    public Student? Student { get; set; }
    /// <summary>Prevents queuing the same alert twice, e.g. "absent:{studentId}:2026-12-18".</summary>
    public string? DedupeKey { get; set; }
    public SmsStatus Status { get; set; }
    /// <summary>Failed attempts rejected by the provider (network outages are not counted).</summary>
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public DateTime? SentAt { get; set; }
    public string? LastError { get; set; }
    public string? ProviderReference { get; set; }
}

public enum SmsProvider { None, Http }

public class SmsSettings : BaseEntity
{
    public SmsProvider Provider { get; set; }
    /// <summary>
    /// For <see cref="SmsProvider.Http"/>: URL with placeholders {to}, {message}, {sender}. Values are URL-encoded.
    /// e.g. https://api.provider.pk/send?key=XXXX&amp;to={to}&amp;from={sender}&amp;text={message}
    /// </summary>
    public string? UrlTemplate { get; set; }
    /// <summary>When set the request is a POST with this body (same placeholders, JSON-escaped when the body looks like JSON).</summary>
    public string? PostBodyTemplate { get; set; }
    /// <summary>Sender ID / mask.</summary>
    public string? SenderId { get; set; }
    /// <summary>Send numbers as 923001234567 instead of 03001234567.</summary>
    public bool InternationalFormat { get; set; } = true;
    /// <summary>Optional text the provider's response must contain for a successful send.</summary>
    public string? SuccessMarker { get; set; }
    public int MaxAttempts { get; set; } = 3;
}
