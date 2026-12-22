using System.Globalization;
using System.Text;
using SchoolMS.Licensing;

namespace SchoolMS.LicenseGen.Core;

/// <summary>One line of the record of issued licences.</summary>
public sealed record IssuedRecord(
    DateTime CreatedAt, string SchoolName, string MachineId, string Edition, int MaxStudents, DateOnly IssuedAt, DateOnly ExpiresAt, string KeyId, string File);

/// <summary>
/// Keeps a CSV record of every licence issued (opens in Excel), so renewals can be looked up later.
/// The private key is never written here.
/// </summary>
public sealed class IssuedLog(string path)
{
    private static readonly string[] Header = ["Created", "School", "Machine ID", "Edition", "Max students", "Issued", "Expires", "Key ID", "File"];

    public string Path => path;

    public void Append(LicenseData license, string keyId, string file, DateTime? createdAt = null)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
        var sb = new StringBuilder();
        if (!System.IO.File.Exists(path)) sb.AppendLine(string.Join(",", Header));
        sb.AppendLine(string.Join(",", new[]
        {
            (createdAt ?? DateTime.Now).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), license.SchoolName, license.MachineId, license.Edition,
            license.MaxStudents.ToString(CultureInfo.InvariantCulture), license.IssuedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            license.ExpiresAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), keyId, file,
        }.Select(Quote)));
        System.IO.File.AppendAllText(path, sb.ToString());
    }

    /// <summary>Newest first. Lines that cannot be read are skipped.</summary>
    public IReadOnlyList<IssuedRecord> Read()
    {
        if (!System.IO.File.Exists(path)) return [];
        var records = new List<IssuedRecord>();
        foreach (var line in System.IO.File.ReadAllLines(path).Skip(1))
        {
            var f = Split(line);
            if (f.Count < 9) continue;
            if (!DateTime.TryParseExact(f[0], "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var created)) continue;
            if (!int.TryParse(f[4], CultureInfo.InvariantCulture, out var max)) continue;
            if (!DateOnly.TryParseExact(f[5], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var issued)) continue;
            if (!DateOnly.TryParseExact(f[6], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expires)) continue;
            records.Add(new IssuedRecord(created, f[1], f[2], f[3], max, issued, expires, f[7], f[8]));
        }
        records.Reverse();
        return records;
    }

    private static string Quote(string value)
    {
        // Leading = + - @ would be run as formulas by Excel.
        if (value.Length > 0 && "=+-@".Contains(value[0], StringComparison.Ordinal)) value = "'" + value;
        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
    }

    private static List<string> Split(string line)
    {
        var fields = new List<string>();
        var sb = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else sb.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { fields.Add(Unescape(sb.ToString())); sb.Clear(); }
            else sb.Append(c);
        }
        fields.Add(Unescape(sb.ToString()));
        return fields;
    }

    private static string Unescape(string v) => v.Length > 1 && v[0] == '\'' && "=+-@".Contains(v[1], StringComparison.Ordinal) ? v[1..] : v;
}
