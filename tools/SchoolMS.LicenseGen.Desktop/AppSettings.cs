using System.IO;
using System.Text.Json;
using SchoolMS.LicenseGen.Core;

namespace SchoolMS.LicenseGen.Desktop;

/// <summary>Small preferences kept in the data folder (settings.json). Never holds the key.</summary>
public sealed class AppSettings
{
    /// <summary>The SchoolMS source folder (with SchoolMS.sln), for "Put my key into SchoolMS".</summary>
    public string? SourceFolder { get; set; }
    /// <summary>Where "Save .lic…" opened last.</summary>
    public string? SaveFolder { get; set; }
    /// <summary>Build installer tab: last version, output folder and PostgreSQL installer.</summary>
    public string? InstallerVersion { get; set; }
    public string? InstallerOutputFolder { get; set; }
    public string? PostgresInstaller { get; set; }

    public static AppSettings Load(VendorPaths paths)
    {
        try
        {
            return File.Exists(paths.Settings) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(paths.Settings)) ?? new() : new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save(VendorPaths paths)
    {
        Directory.CreateDirectory(paths.Root);
        File.WriteAllText(paths.Settings, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
