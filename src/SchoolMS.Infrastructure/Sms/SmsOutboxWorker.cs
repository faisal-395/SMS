using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Messaging;
using SchoolMS.Licensing;

namespace SchoolMS.Infrastructure.Sms;

/// <summary>Background service that drains the SMS outbox every few seconds.</summary>
public sealed class SmsOutboxWorker(IServiceScopeFactory scopes, ICurrentSchool school, ILogger<SmsOutboxWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(20);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Give startup (migrations, seeding) a moment.
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        using var timer = new PeriodicTimer(Interval);
        do
        {
            if (!school.IsConfigured) continue;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<SmsDispatcher>();
                DispatchResult result;
                do
                {
                    result = await dispatcher.ProcessAsync(50, stoppingToken);
                    if (result.DidWork)
                        logger.LogInformation("SMS outbox: {Sent} sent, {Rejected} rejected, {Deferred} deferred, {Expired} expired",
                            result.Sent, result.Rejected, result.Deferred, result.Expired);
                } while (result.Sent >= 50 && !stoppingToken.IsCancellationRequested);
            }
            catch (LicenseReadOnlyException)
            {
                // Read-only licence: messages stay queued.
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "SMS outbox run failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
