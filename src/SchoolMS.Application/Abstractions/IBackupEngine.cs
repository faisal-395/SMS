namespace SchoolMS.Application.Abstractions;

public enum BackupKind { Auto, Manual, BeforeRestore, BeforeUpgrade }

public sealed record BackupFile(string Name, long SizeBytes, DateTime CreatedUtc, BackupKind Kind);

/// <summary>Machine-level backup options (kept in data/backup-settings.json, not the database, so a restore never changes them).</summary>
public sealed record BackupSettings(string? SecondPath = null, int KeepCount = 30);

/// <summary>PostgreSQL backups (pg_dump custom format) to the backups folder, plus an optional second copy (USB / D drive).</summary>
public interface IBackupEngine
{
    BackupSettings Settings { get; }
    Task SaveSettingsAsync(BackupSettings settings, CancellationToken ct = default);

    /// <summary>Newest first.</summary>
    IReadOnlyList<BackupFile> List();
    DateTime? LastSuccessUtc { get; }
    /// <summary>The last backup or copy error, cleared by the next success.</summary>
    string? LastError { get; }
    bool IsBusy { get; }

    Task<BackupFile> BackupAsync(BackupKind kind, CancellationToken ct = default);
    /// <summary>Full path of a backup in the backups folder, or null if the name is not one.</summary>
    string? PathOf(string name);
    /// <summary>Takes a safety backup, restores the file into a new database and swaps it in, then applies migrations.</summary>
    Task RestoreAsync(string filePath, CancellationToken ct = default);
}
