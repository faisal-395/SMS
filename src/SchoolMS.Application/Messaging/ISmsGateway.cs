using SchoolMS.Domain.Messaging;

namespace SchoolMS.Application.Messaging;

public enum SmsSendOutcome
{
    Sent,
    /// <summary>No gateway is configured: the message stays pending.</summary>
    NotConfigured,
    /// <summary>Network problem (offline, timeout, 5xx): retried later without counting an attempt.</summary>
    Transient,
    /// <summary>The provider refused the message: counts towards MaxAttempts.</summary>
    Rejected,
}

public sealed record SmsSendResult(SmsSendOutcome Outcome, string? Error = null, string? Reference = null)
{
    public static SmsSendResult Ok(string? reference = null) => new(SmsSendOutcome.Sent, null, reference);
}

/// <summary>Sends one SMS. Implementations live in Infrastructure/Sms; the outbox dispatcher picks one by provider.</summary>
public interface ISmsGateway
{
    SmsProvider Provider { get; }
    Task<SmsSendResult> SendAsync(string mobile, string text, SmsSettings settings, CancellationToken ct = default);
}
