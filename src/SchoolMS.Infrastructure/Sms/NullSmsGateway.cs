using Microsoft.Extensions.Logging;
using SchoolMS.Application.Messaging;
using SchoolMS.Domain.Messaging;

namespace SchoolMS.Infrastructure.Sms;

/// <summary>Default when no provider is configured: logs and leaves the message pending in the outbox.</summary>
public sealed class NullSmsGateway(ILogger<NullSmsGateway> logger) : ISmsGateway
{
    public SmsProvider Provider => SmsProvider.None;

    public Task<SmsSendResult> SendAsync(string mobile, string text, SmsSettings settings, CancellationToken ct = default)
    {
        logger.LogDebug("No SMS provider configured; message to {Mobile} stays queued: {Text}", mobile, text);
        return Task.FromResult(new SmsSendResult(SmsSendOutcome.NotConfigured, "No SMS provider is configured."));
    }
}
