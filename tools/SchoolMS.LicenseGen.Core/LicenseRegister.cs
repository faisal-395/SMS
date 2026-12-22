using System.Globalization;
using System.Text;
using System.Text.Json;
using SchoolMS.Licensing;

namespace SchoolMS.LicenseGen.Core;

/// <summary>A licence the vendor issued, with the school's contact details needed to renew or support it.</summary>
public sealed record IssuedLicense
{
    /// <summary>Short id for the register (not part of the signed licence).</summary>
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
    public required LicenseData License { get; init; }
    /// <summary>The full .lic text, so it can be copied or saved again later.</summary>
    public required string Text { get; init; }
    public string? ContactName { get; init; }
    public string? Phone { get; init; }
    public string? City { get; init; }
    public decimal? Price { get; init; }
    public string? Notes { get; init; }
    /// <summary>The register id of the licence this one renews or replaces.</summary>
    public string? Replaces { get; init; }
    public string? KeyId { get; init; }
    public DateTime IssuedAtUtc { get; init; } = DateTime.UtcNow;

    public string Status(DateOnly today)
    {
        var days = License.ExpiresAt.DayNumber - today.DayNumber;
        return days < 0 ? "Expired" : days <= LicenseEvaluator.ExpiringSoonDays ? $"Expires in {days} d" : "Active";
    }
}

/// <summary>JSON register of every licence issued (the vendor's sales record), plus a copy of each .lic file.</summary>
public sealed class LicenseRegister(VendorPaths paths)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public IReadOnlyList<IssuedLicense> List()
    {
        if (!File.Exists(paths.Register)) return [];
        return JsonSerializer.Deserialize<List<IssuedLicense>>(File.ReadAllText(paths.Register), Json) ?? [];
    }

    /// <summary>Newest first; matches school, contact, phone, city, computer ID or register id.</summary>
    public IReadOnlyList<IssuedLicense> Search(string? term)
    {
        var all = List().OrderByDescending(l => l.IssuedAtUtc);
        if (string.IsNullOrWhiteSpace(term)) return all.ToList();
        var t = term.Trim();
        var compact = t.Replace("-", "", StringComparison.Ordinal);
        return all.Where(l => l.License.SchoolName.Contains(t, StringComparison.OrdinalIgnoreCase)
                              || (l.ContactName ?? "").Contains(t, StringComparison.OrdinalIgnoreCase)
                              || (l.Phone ?? "").Replace("-", "", StringComparison.Ordinal).Contains(compact, StringComparison.Ordinal)
                              || (l.City ?? "").Contains(t, StringComparison.OrdinalIgnoreCase)
                              || l.Id.Contains(t, StringComparison.OrdinalIgnoreCase)
                              || l.License.MachineId.Replace("-", "", StringComparison.Ordinal).Contains(compact, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>Adds the licence and saves a copy of its .lic file in the data folder. Returns that file's path.</summary>
    public string Add(IssuedLicense license)
    {
        var all = List().ToList();
        all.Add(license);
        Write(all);
        Directory.CreateDirectory(paths.Licences);
        var file = Path.Combine(paths.Licences, $"{license.Id}-{LicenseIssuer.SuggestedFileName(license.License)}");
        File.WriteAllText(file, license.Text);
        return file;
    }

    /// <summary>Removes licences from the register (by id). Their .lic copies stay in the data folder.</summary>
    public int Remove(IReadOnlyCollection<string> ids)
    {
        var all = List().ToList();
        var removed = all.RemoveAll(l => ids.Contains(l.Id, StringComparer.OrdinalIgnoreCase));
        if (removed > 0) Write(all);
        return removed;
    }

    /// <summary>The register as CSV for Excel.</summary>
    public string ExportCsv(DateOnly today)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Id,School,Contact,Phone,City,Computer ID,Package,Modules,Max students,Issued,Valid until,Status,Price,Notes,Replaces,Key ID");
        foreach (var l in List().OrderByDescending(l => l.IssuedAtUtc))
        {
            sb.AppendLine(string.Join(",", new[]
            {
                l.Id, l.License.SchoolName, l.ContactName ?? "", l.Phone ?? "", l.City ?? "", l.License.MachineId, l.License.Edition,
                string.Join(" + ", l.License.Features.Select(LicenseModules.DisplayName)), l.License.MaxStudents.ToString(CultureInfo.InvariantCulture),
                l.License.IssuedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), l.License.ExpiresAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                l.Status(today), l.Price?.ToString(CultureInfo.InvariantCulture) ?? "", l.Notes ?? "", l.Replaces ?? "", l.KeyId ?? "",
            }.Select(Csv)));
        }
        return sb.ToString();
    }

    private static string Csv(string value)
    {
        // Leading = + - @ would be run as formulas by Excel.
        if (value.Length > 0 && "=+-@".Contains(value[0], StringComparison.Ordinal)) value = "'" + value;
        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
    }

    private void Write(List<IssuedLicense> all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(paths.Register)!);
        // Write to a temp file first so a crash never leaves half a register.
        var temp = paths.Register + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(all, Json));
        File.Move(temp, paths.Register, overwrite: true);
    }
}
