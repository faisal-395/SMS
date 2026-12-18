using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using SchoolMS.Application.Abstractions;

namespace SchoolMS.Infrastructure.Backup;

/// <summary>
/// Backups with pg_dump (custom format) and restores with pg_restore. A restore goes into a NEW database which is
/// swapped in only when pg_restore succeeds, so a bad file never damages the live data.
/// </summary>
public sealed partial class PgBackupEngine(IConfiguration configuration, StoragePaths paths, IServiceProvider services, ILogger<PgBackupEngine> logger)
    : IBackupEngine
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string SettingsFile => Path.Combine(paths.Data, "backup-settings.json");
    private BackupSettings? _settings;

    public string? LastError { get; private set; }
    public bool IsBusy => _gate.CurrentCount == 0;

    public BackupSettings Settings => _settings ??= LoadSettings();

    public async Task SaveSettingsAsync(BackupSettings settings, CancellationToken ct = default)
    {
        await File.WriteAllTextAsync(SettingsFile, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }), ct);
        _settings = settings;
    }

    public IReadOnlyList<BackupFile> List() =>
        Directory.Exists(paths.Backups)
            ? new DirectoryInfo(paths.Backups).GetFiles("schoolms-*.dump")
                .Select(f => new BackupFile(f.Name, f.Length, f.LastWriteTimeUtc, KindOf(f.Name)))
                .OrderByDescending(f => f.Name, StringComparer.Ordinal)
                .ToList()
            : [];

    public DateTime? LastSuccessUtc => List().Where(f => f.SizeBytes > 0).Select(f => (DateTime?)f.CreatedUtc).FirstOrDefault();

    public string? PathOf(string name)
    {
        if (!FileName().IsMatch(name)) return null;
        var full = Path.Combine(paths.Backups, name);
        return File.Exists(full) ? full : null;
    }

    public async Task<BackupFile> BackupAsync(BackupKind kind, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await BackupCoreAsync(kind, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RestoreAsync(string filePath, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await BackupCoreAsync(BackupKind.BeforeRestore, ct);
            var cs = Connection();
            var live = cs.Database ?? throw new InvalidOperationException("The connection string has no database name.");
            var stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            var incoming = $"{live}_restore_{stamp}";
            var old = $"{live}_old_{stamp}";

            await AdminSqlAsync($"CREATE DATABASE {Q(incoming)}", ct);
            try
            {
                await RunAsync("pg_restore", ["--no-owner", "--no-privileges", "--exit-on-error", "-d", incoming, filePath], cs, ct);
            }
            catch
            {
                await AdminSqlAsync($"DROP DATABASE IF EXISTS {Q(incoming)} WITH (FORCE)", CancellationToken.None);
                throw;
            }

            // Swap: close our pooled connections, kick the others, rename. Retried because a request can reconnect in between.
            for (var attempt = 1; ; attempt++)
            {
                NpgsqlConnection.ClearAllPools();
                try
                {
                    await AdminSqlAsync($"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{live.Replace("'", "''")}' AND pid <> pg_backend_pid()", ct);
                    await AdminSqlAsync($"ALTER DATABASE {Q(live)} RENAME TO {Q(old)}", ct);
                    break;
                }
                catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ObjectInUse && attempt < 5)
                {
                    await Task.Delay(500, ct);
                }
            }
            await AdminSqlAsync($"ALTER DATABASE {Q(incoming)} RENAME TO {Q(live)}", CancellationToken.None);
            await AdminSqlAsync($"DROP DATABASE IF EXISTS {Q(old)} WITH (FORCE)", CancellationToken.None);
            NpgsqlConnection.ClearAllPools();
            logger.LogWarning("Database restored from {File}", Path.GetFileName(filePath));

            // An older backup may need newer migrations; then reload the school and licence state.
            await services.InitialiseDatabaseAsync(CancellationToken.None);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<BackupFile> BackupCoreAsync(BackupKind kind, CancellationToken ct)
    {
        Directory.CreateDirectory(paths.Backups);
        var name = $"schoolms-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}-{Suffix(kind)}.dump";
        var target = Path.Combine(paths.Backups, name);
        var temp = target + ".part";
        var cs = Connection();
        try
        {
            await RunAsync("pg_dump", ["-Fc", "-Z", "6", "-f", temp, cs.Database!], cs, ct);
            File.Move(temp, target);
        }
        catch (Exception ex)
        {
            File.Delete(temp);
            LastError = $"Backup failed: {ex.Message}";
            logger.LogError(ex, "Backup failed");
            throw;
        }
        LastError = null;
        Prune(paths.Backups, Settings.KeepCount);
        logger.LogInformation("Backup written: {File}", name);

        if (Settings.SecondPath is { } second)
        {
            try
            {
                Directory.CreateDirectory(second);
                File.Copy(target, Path.Combine(second, name), overwrite: true);
                Prune(second, Settings.KeepCount);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                LastError = $"Backup saved, but copying to {second} failed: {ex.Message}";
                logger.LogWarning(ex, "Copy of backup to {Path} failed", second);
            }
        }
        var info = new FileInfo(target);
        return new BackupFile(name, info.Length, info.LastWriteTimeUtc, kind);
    }

    private static void Prune(string folder, int keep)
    {
        foreach (var old in new DirectoryInfo(folder).GetFiles("schoolms-*.dump").OrderByDescending(f => f.Name, StringComparer.Ordinal).Skip(keep))
        {
            try { old.Delete(); }
            catch (IOException) { /* in use (e.g. being downloaded): try again next time */ }
        }
    }

    private async Task RunAsync(string tool, IReadOnlyList<string> args, NpgsqlConnectionStringBuilder cs, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(FindTool(tool))
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in new[] { "-h", cs.Host ?? "localhost", "-p", cs.Port.ToString(CultureInfo.InvariantCulture), "-U", cs.Username ?? "postgres", "--no-password" }.Concat(args))
            psi.ArgumentList.Add(a);
        psi.Environment["PGPASSWORD"] = cs.Password ?? "";
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start {tool}.");
        var stderr = p.StandardError.ReadToEndAsync(ct);
        await p.StandardOutput.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0)
        {
            var message = (await stderr).Trim();
            throw new InvalidOperationException($"{tool} failed: {(message.Length > 400 ? message[..400] : message)}");
        }
    }

    /// <summary>Backup:PgBinPath, then PATH, then the newest PostgreSQL under Program Files.</summary>
    private string FindTool(string tool)
    {
        var exe = OperatingSystem.IsWindows() ? tool + ".exe" : tool;
        var candidates = new List<string>();
        if (configuration["Backup:PgBinPath"] is { Length: > 0 } bin) candidates.Add(Path.Combine(bin, exe));
        candidates.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(d => Path.Combine(d, exe)));
        if (OperatingSystem.IsWindows())
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL");
            if (Directory.Exists(root))
                candidates.AddRange(Directory.GetDirectories(root)
                    .OrderByDescending(d => int.TryParse(Path.GetFileName(d), out var v) ? v : 0)
                    .Select(d => Path.Combine(d, "bin", exe)));
        }
        return candidates.FirstOrDefault(File.Exists)
               ?? throw new InvalidOperationException($"{exe} was not found. Set Backup:PgBinPath to PostgreSQL's bin folder.");
    }

    private NpgsqlConnectionStringBuilder Connection() =>
        new(configuration.GetConnectionString("Default") ?? DependencyInjection.DefaultConnection);

    private async Task AdminSqlAsync(string sql, CancellationToken ct)
    {
        var cs = Connection();
        cs.Database = "postgres";
        cs.Pooling = false;
        await using var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static string Q(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";

    private BackupSettings LoadSettings()
    {
        try
        {
            return File.Exists(SettingsFile) ? JsonSerializer.Deserialize<BackupSettings>(File.ReadAllText(SettingsFile)) ?? new() : new();
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Backup settings file is damaged; using defaults");
            return new();
        }
    }

    private static string Suffix(BackupKind kind) => kind switch
    {
        BackupKind.Manual => "manual",
        BackupKind.BeforeRestore => "before-restore",
        BackupKind.BeforeUpgrade => "before-upgrade",
        _ => "auto",
    };

    private static BackupKind KindOf(string name) =>
        name.EndsWith("-manual.dump", StringComparison.Ordinal) ? BackupKind.Manual
        : name.EndsWith("-before-restore.dump", StringComparison.Ordinal) ? BackupKind.BeforeRestore
        : name.EndsWith("-before-upgrade.dump", StringComparison.Ordinal) ? BackupKind.BeforeUpgrade
        : BackupKind.Auto;

    [GeneratedRegex(@"^schoolms-\d{8}-\d{6}-[a-z-]+\.dump$")]
    private static partial Regex FileName();
}

/// <summary>Takes the daily backup: checks every 30 minutes and backs up when the last good one is a day old.</summary>
public sealed class BackupWorker(IBackupEngine engine, ILogger<BackupWorker> logger) : Microsoft.Extensions.Hosting.BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(30));
        do
        {
            if (engine.LastSuccessUtc is not { } last || DateTime.UtcNow - last > TimeSpan.FromHours(23))
            {
                try
                {
                    await engine.BackupAsync(BackupKind.Auto, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Daily backup failed; will retry in 30 minutes");
                }
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
