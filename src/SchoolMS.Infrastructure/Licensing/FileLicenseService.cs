using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SchoolMS.Application.Abstractions;
using SchoolMS.Domain.Schools;
using SchoolMS.Infrastructure.Persistence;
using SchoolMS.Licensing;

namespace SchoolMS.Infrastructure.Licensing;

/// <summary>
/// The real licence check: reads data/license.lic, verifies the vendor signature and the dates, and guards against the
/// clock being turned back. Without a licence file SchoolMS runs a free <see cref="LicenseEvaluator.TrialDays"/>-day
/// trial from its first start (all modules), then goes read-only. Refreshed at startup, by <see cref="LicenseMonitor"/>, and after activation.
/// </summary>
public sealed class FileLicenseService(
    StoragePaths paths, IServiceScopeFactory scopes, IClock clock, ILogger<FileLicenseService> logger, LicensePublicKey? publicKey = null)
    : ILicenseService, ILicenseActivation
{
    private sealed record Snapshot(LicenseStatus Status, string? Message, LicenseData? License, DateOnly? TrialEnds = null);

    private volatile Snapshot _state = new(LicenseStatus.Invalid, "The licence has not been checked yet.", null);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public LicenseStatus Status => _state.Status;
    /// <summary>The licence's limit; no limit during the trial.</summary>
    public int MaxStudents => _state.License?.MaxStudents ?? (IsTrial ? int.MaxValue : 0);
    public DateOnly? ExpiresOn => _state.License?.ExpiresAt ?? _state.TrialEnds;
    public string? SchoolName => _state.License?.SchoolName;
    public string? Message => _state.Message;
    public LicenseData? Current => _state.License;
    public bool IsTrial => _state.TrialEnds is not null;
    public DateOnly? TrialEndsOn => _state.TrialEnds;

    /// <summary>A genuine licence (also once expired) grants its own modules; otherwise all stay visible, read-only.</summary>
    public IReadOnlySet<string> Modules => _state is { Status: LicenseStatus.Valid or LicenseStatus.ExpiringSoon or LicenseStatus.Expired, License: { } l }
        ? LicenseModules.Granted(l)
        : LicenseModules.All.ToHashSet();

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            SignedLicense? signed = null;
            if (File.Exists(paths.LicenseFile))
            {
                try
                {
                    signed = LicenseCodec.Read(await File.ReadAllTextAsync(paths.LicenseFile, ct));
                }
                catch (FormatException ex)
                {
                    Set(new Snapshot(LicenseStatus.Invalid, "The licence file is damaged. Please activate again.", null));
                    logger.LogWarning(ex, "Licence file {File} could not be read", paths.LicenseFile);
                    return;
                }
            }
            if (signed is null)
            {
                var (trial, ends) = await EvaluateTrialAsync(ct);
                Set(new Snapshot(trial.Status, trial.Message, null, ends));
                return;
            }
            var result = await EvaluateAsync(signed, ct);
            Set(new Snapshot(result.Status, result.Message, signed.License));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ActivationResult> ActivateAsync(string licenseText, CancellationToken ct = default)
    {
        SignedLicense signed;
        try
        {
            signed = LicenseCodec.Read(licenseText);
        }
        catch (FormatException ex)
        {
            return new ActivationResult(false, ex.Message);
        }
        var result = await EvaluateAsync(signed, ct);
        if (result.Status is LicenseStatus.Invalid or LicenseStatus.Expired)
            return new ActivationResult(false, result.Message ?? "This licence cannot be used.");

        Directory.CreateDirectory(Path.GetDirectoryName(paths.LicenseFile)!);
        var temp = paths.LicenseFile + ".tmp";
        await File.WriteAllTextAsync(temp, LicenseCodec.Write(signed), ct);
        File.Move(temp, paths.LicenseFile, overwrite: true);
        logger.LogInformation("Licence activated for {School}, {Max} students, until {Expires}", signed.License.SchoolName, signed.License.MaxStudents, signed.License.ExpiresAt);
        await RefreshAsync(ct);
        return new ActivationResult(true, $"Activated for {signed.License.SchoolName} until {signed.License.ExpiresAt:dd MMM yyyy}.");
    }

    private async Task<LicenseEvaluation> EvaluateAsync(SignedLicense signed, CancellationToken ct)
    {
        var today = clock.Today;
        var (lastSeen, _) = await StateAsync(today, ct);
        var valid = LicenseVerifier.IsSignatureValid(signed, publicKey?.Pem);
        return LicenseEvaluator.Evaluate(signed, valid, today, lastSeen);
    }

    private async Task<(LicenseEvaluation Result, DateOnly Ends)> EvaluateTrialAsync(CancellationToken ct)
    {
        var today = clock.Today;
        var (lastSeen, started) = await StateAsync(today, ct);
        // Before the first-run setup there is no database row yet: the trial starts with it.
        var day1 = started ?? today;
        return (LicenseEvaluator.EvaluateTrial(day1, today, lastSeen), LicenseEvaluator.TrialLastDay(day1));
    }

    /// <summary>
    /// Reads the last date seen and moves it forward to today (never back), and the trial's first day (set the first
    /// time). Returns the last date seen before today's visit.
    /// </summary>
    private async Task<(DateOnly? LastSeen, DateOnly? TrialStarted)> StateAsync(DateOnly today, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (!scope.ServiceProvider.GetRequiredService<ICurrentSchool>().IsConfigured) return (null, null);
            await using var db = scope.ServiceProvider.GetRequiredService<AppDbContextFactory>().CreateDbContext();
            var state = await db.LicenseStates.FirstOrDefaultAsync(ct);
            var previous = state?.LastSeenOn;
            if (state is null) db.LicenseStates.Add(state = new LicenseState { LastSeenOn = today, TrialStartedOn = today });
            else
            {
                if (today > state.LastSeenOn) state.LastSeenOn = today;
                // Databases from before the trial existed: count from the first date SchoolMS recorded.
                state.TrialStartedOn ??= state.CreatedAt == default ? today : DateOnly.FromDateTime(state.CreatedAt);
            }
            await db.SaveChangesAsync(ct);
            return (previous, state.TrialStartedOn);
        }
        catch (Exception ex) when (ex is DbUpdateException or Npgsql.NpgsqlException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Could not read or update the licence last-seen date");
            return (null, null);
        }
    }

    private bool _logged;

    private void Set(Snapshot next)
    {
        var previous = _state;
        _state = next;
        if (!_logged || previous.Status != next.Status || previous.Message != next.Message)
        {
            _logged = true;
            if (next.TrialEnds is { } ends && next.Status is LicenseStatus.Valid or LicenseStatus.ExpiringSoon)
                logger.LogInformation("Free trial: all modules until {Ends}", ends);
            else if (next.Status is LicenseStatus.Valid or LicenseStatus.ExpiringSoon)
                logger.LogInformation("Licence status: {Status}, {School}, until {Expires}", next.Status, next.License?.SchoolName, next.License?.ExpiresAt);
            else
                logger.LogWarning("Licence status: {Status}. {Message}", next.Status, next.Message);
        }
    }
}

/// <summary>Re-checks the licence every few hours, so expiry and the clock are noticed without a restart.</summary>
public sealed class LicenseMonitor(ILicenseService license, ILogger<LicenseMonitor> logger) : Microsoft.Extensions.Hosting.BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await license.RefreshAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Licence check failed");
            }
        }
    }
}
