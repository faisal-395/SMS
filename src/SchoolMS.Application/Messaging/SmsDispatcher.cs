using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Domain.Messaging;

namespace SchoolMS.Application.Messaging;

/// <summary>
/// Sends pending outbox messages through the configured gateway. Run by a background service.
/// Network failures leave messages pending (no attempt counted) so an offline school loses
/// nothing; provider rejections count towards MaxAttempts and then the message is Failed.
/// </summary>
public sealed class SmsDispatcher(IAppDbContextFactory dbFactory, IEnumerable<ISmsGateway> gateways, IClock clock, SchoolMS.Licensing.ILicenseService license)
{
    public static readonly TimeSpan OfflineRetry = TimeSpan.FromMinutes(2);

    /// <summary>Back-off after a provider rejection: 5, 10, 20 … minutes, at most 2 hours.</summary>
    public static TimeSpan RejectedRetry(int attempts) => TimeSpan.FromMinutes(Math.Min(120, 5 * Math.Pow(2, Math.Max(0, attempts - 1))));

    public async Task<DispatchResult> ProcessAsync(int batchSize = 50, CancellationToken ct = default)
    {
        // SMS is a licence module: without it nothing is sent (queued messages wait until it is added).
        if (!license.HasModule(SchoolMS.Licensing.LicenseModules.Sms)) return new DispatchResult(0, 0, 0, 0, true);
        await using var db = dbFactory.Create();
        var now = clock.UtcNow;
        var due = await db.SmsOutbox.Where(m => m.Status == SmsStatus.Pending && m.NextAttemptAt <= now)
            .OrderBy(m => m.NextAttemptAt).ThenBy(m => m.CreatedAt).Take(batchSize).ToListAsync(ct);
        if (due.Count == 0) return new DispatchResult(0, 0, 0, 0, false);

        // An "absent today" alert is wrong the next day: expire ones that could not go out in time.
        var expired = 0;
        foreach (var m in due.Where(m => m.Purpose == SmsPurpose.AbsentAlert && DateOnly.FromDateTime(clock.ToLocal(m.CreatedAt)) < clock.Today))
        {
            m.Status = SmsStatus.Cancelled;
            m.LastError = "Expired: could not be sent on the day of the absence.";
            expired++;
        }
        if (expired > 0) await db.SaveChangesAsync(ct);

        var settings = await db.SmsSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new SmsSettings();
        var gateway = gateways.FirstOrDefault(g => g.Provider == settings.Provider);
        // With no provider the NullSmsGateway answers NotConfigured and messages simply wait.
        if (gateway is null) return new DispatchResult(0, 0, 0, expired, true);

        int sent = 0, rejected = 0, deferred = 0;
        foreach (var m in due.Where(m => m.Status == SmsStatus.Pending))
        {
            ct.ThrowIfCancellationRequested();
            var result = await gateway.SendAsync(m.To, m.Body, settings, ct);
            switch (result.Outcome)
            {
                case SmsSendOutcome.Sent:
                    m.Status = SmsStatus.Sent;
                    m.SentAt = clock.UtcNow;
                    m.ProviderReference = Trim(result.Reference, 100);
                    m.LastError = null;
                    sent++;
                    break;
                case SmsSendOutcome.Rejected:
                    m.Attempts++;
                    m.LastError = Trim(result.Error, 500);
                    if (m.Attempts >= settings.MaxAttempts) m.Status = SmsStatus.Failed;
                    else m.NextAttemptAt = clock.UtcNow + RejectedRetry(m.Attempts);
                    rejected++;
                    break;
                default:
                    // Offline or gateway not ready: leave everything pending and try again later.
                    m.LastError = Trim(result.Error, 500);
                    m.NextAttemptAt = clock.UtcNow + OfflineRetry;
                    deferred++;
                    break;
            }
            await db.SaveChangesAsync(ct);
            if (result.Outcome is SmsSendOutcome.Transient or SmsSendOutcome.NotConfigured)
            {
                // Push the rest of the batch back too, so they are not hammered while offline.
                foreach (var rest in due.Where(x => x.Status == SmsStatus.Pending && x.NextAttemptAt <= now)) rest.NextAttemptAt = clock.UtcNow + OfflineRetry;
                await db.SaveChangesAsync(ct);
                return new DispatchResult(sent, rejected, deferred, expired, result.Outcome == SmsSendOutcome.NotConfigured);
            }
        }
        return new DispatchResult(sent, rejected, deferred, expired, false);
    }

    private static string? Trim(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}
