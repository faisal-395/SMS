using System.Text.Json;

namespace SchoolMS.LicenseGen.Desktop;

/// <summary>
/// Remembers where the private key is and where licences were saved last.
/// Stored in %APPDATA%\SchoolMS License Generator. The key itself is never copied here.
/// </summary>
public sealed class AppSettings
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SchoolMS License Generator");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    /// <summary>The CSV record of issued licences.</summary>
    public static string IssuedLogPath => Path.Combine(Folder, "issued-licences.csv");

    public string? PrivateKeyPath { get; set; }
    public string? OutputFolder { get; set; }

    public static AppSettings Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new() : new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
