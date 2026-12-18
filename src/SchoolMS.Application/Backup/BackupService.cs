using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;

namespace SchoolMS.Application.Backup;

/// <summary>Backup and restore for the Admin pages: permission checks and upload validation around <see cref="IBackupEngine"/>.</summary>
public sealed class BackupService(IBackupEngine engine, ICurrentUser user, StoragePaths paths, IClock clock)
{
    public const long MaxUploadBytes = 2L * 1024 * 1024 * 1024;
    /// <summary>The dashboard warns when the last good backup is older than this.</summary>
    public static readonly TimeSpan WarnAfter = TimeSpan.FromDays(2);

    public static bool IsOverdue(DateTime? lastSuccessUtc, DateTime nowUtc) => lastSuccessUtc is not { } last || nowUtc - last > WarnAfter;

    public bool Overdue => IsOverdue(engine.LastSuccessUtc, clock.UtcNow);

    public BackupStatus Status()
    {
        user.Demand(Permissions.Admin.Backup);
        return new BackupStatus(engine.Settings, engine.List(), engine.LastSuccessUtc, engine.LastError, engine.IsBusy, Overdue, paths.Backups);
    }

    public Task SaveSettingsAsync(BackupSettings settings, CancellationToken ct = default)
    {
        user.Demand(Permissions.Admin.Backup);
        var second = string.IsNullOrWhiteSpace(settings.SecondPath) ? null : settings.SecondPath.Trim();
        if (second is not null && !Path.IsPathFullyQualified(second))
            throw new BusinessRuleException("The second backup folder must be a full path, e.g. E:\\SchoolMS-Backups.");
        if (settings.KeepCount is < 3 or > 365) throw new BusinessRuleException("Keep between 3 and 365 backups.");
        return engine.SaveSettingsAsync(settings with { SecondPath = second }, ct);
    }

    public Task<BackupFile> BackupNowAsync(CancellationToken ct = default)
    {
        user.Demand(Permissions.Admin.Backup);
        return engine.BackupAsync(BackupKind.Manual, ct);
    }

    public string? DownloadPath(string name)
    {
        user.Demand(Permissions.Admin.Backup);
        return engine.PathOf(name);
    }

    public Task RestoreAsync(string name, CancellationToken ct = default)
    {
        user.Demand(Permissions.Admin.Backup);
        var path = engine.PathOf(name) ?? throw new NotFoundException("Backup");
        return engine.RestoreAsync(path, ct);
    }

    /// <summary>Restores an uploaded backup file (e.g. from a USB drive). The file must be a SchoolMS/PostgreSQL custom-format dump.</summary>
    public async Task RestoreUploadAsync(Stream upload, CancellationToken ct = default)
    {
        user.Demand(Permissions.Admin.Backup);
        var temp = Path.Combine(paths.Backups, $"upload-{Guid.CreateVersion7():N}.tmp");
        try
        {
            await using (var file = File.Create(temp))
            {
                await upload.CopyToAsync(file, ct);
            }
            if (!await IsPgDumpAsync(temp, ct)) throw new BusinessRuleException("This is not a SchoolMS backup file (.dump).");
            await engine.RestoreAsync(temp, ct);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    /// <summary>pg_dump custom-format files start with "PGDMP".</summary>
    public static async Task<bool> IsPgDumpAsync(string path, CancellationToken ct = default)
    {
        var header = new byte[5];
        await using var f = File.OpenRead(path);
        return await f.ReadAtLeastAsync(header, 5, throwOnEndOfStream: false, ct) == 5 && header.SequenceEqual("PGDMP"u8.ToArray());
    }
}

public sealed record BackupStatus(BackupSettings Settings, IReadOnlyList<BackupFile> Files, DateTime? LastSuccessUtc, string? LastError, bool IsBusy, bool Overdue, string Folder);
