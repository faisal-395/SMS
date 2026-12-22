using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SchoolMS.Application.Abstractions;
using SchoolMS.Domain.Schools;
using SchoolMS.Infrastructure.Persistence;
using SchoolMS.Licensing;

namespace SchoolMS.Infrastructure.Licensing;

/// <summary>
/// The real licence check: reads data/license.lic, verifies the vendor signature, the machine ID and the dates,
/// and guards against the clock being turned back. Refreshed at startup, by <see cref="LicenseMonitor"/>, and after activation.
/// </summary>
public sealed class FileLicenseService(
    StoragePaths paths, IServiceScopeFactory scopes, IClock clock, ILogger<FileLicenseService> logger, LicensePublicKey? publicKey = null)
    : ILicenseService, ILicenseActivation
{
    private sealed record Snapshot(LicenseStatus Status, string? Message, LicenseData? License);

    private volatile Snapshot _state = new(LicenseStatus.Invalid, "The licence has not been checked yet.", null);
    private readonly Lazy<string> _machineId = new(SchoolMS.Licensing.MachineId.ForThisComputer, LazyThreadSafetyMode.ExecutionAndPublication);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public LicenseStatus Status => _state.Status;
    public int MaxStudents => _state.License?.MaxStudents ?? 0;
    public DateOnly? ExpiresOn => _state.License?.ExpiresAt;
    public string? SchoolName => _state.License?.SchoolName;
    public string? Message => _state.Message;
    public string MachineId => _machineId.Value;
    public LicenseData? Current => _state.License;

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
            var result = await EvaluateAsync(signed, ct);
            Set(new Snapshot(result.Status, result.Message, signed?.License));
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

    private async Task<LicenseEvaluation> EvaluateAsync(SignedLicense? signed, CancellationToken ct)
    {
        var today = clock.Today;
        var lastSeen = await LastSeenAsync(today, ct);
        var valid = signed is not null && LicenseVerifier.IsSignatureValid(signed, publicKey?.Pem);
        return LicenseEvaluator.Evaluate(signed, valid, MachineId, today, lastSeen);
    }

    /// <summary>Reads the last date seen and moves it forward to today. Never moves it back.</summary>
    private async Task<DateOnly?> LastSeenAsync(DateOnly today, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (!scope.ServiceProvider.GetRequiredService<ICurrentSchool>().IsConfigured) return null;
            await using var db = scope.ServiceProvider.GetRequiredService<AppDbContextFactory>().CreateDbContext();
            var state = await db.LicenseStates.FirstOrDefaultAsync(ct);
            var previous = state?.LastSeenOn;
            if (state is null) db.LicenseStates.Add(new LicenseState { LastSeenOn = today });
            else if (today > state.LastSeenOn) state.LastSeenOn = today;
            await db.SaveChangesAsync(ct);
            return previous;
        }
        catch (Exception ex) when (ex is DbUpdateException or Npgsql.NpgsqlException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Could not read or update the licence last-seen date");
            return null;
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
            if (next.Status is LicenseStatus.Valid or LicenseStatus.ExpiringSoon)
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
