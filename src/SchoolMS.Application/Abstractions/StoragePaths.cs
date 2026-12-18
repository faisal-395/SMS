namespace SchoolMS.Application.Abstractions;

/// <summary>
/// Where the app keeps files. DataRoot is the content root in development and
/// C:\ProgramData\SchoolMS when installed (config key Storage:DataRoot).
/// </summary>
public sealed class StoragePaths(string dataRoot)
{
    public string DataRoot { get; } = Path.GetFullPath(dataRoot);
    public string Data => Path.Combine(DataRoot, "data");
    public string Uploads => Path.Combine(Data, "uploads");
    public string LicenseFile => Path.Combine(Data, "license.lic");
    public string Logs => Path.Combine(DataRoot, "logs");
    public string Backups => Path.Combine(DataRoot, "backups");

    public void EnsureCreated()
    {
        foreach (var dir in new[] { Data, Uploads, Logs, Backups }) Directory.CreateDirectory(dir);
    }

    /// <summary>Resolves a stored relative upload path, refusing anything that escapes the uploads folder.</summary>
    public string? ResolveUpload(string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative)) return null;
        var full = Path.GetFullPath(Path.Combine(Uploads, relative));
        return full.StartsWith(Path.GetFullPath(Uploads) + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? full : null;
    }
}
