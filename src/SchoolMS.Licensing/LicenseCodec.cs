using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SchoolMS.Licensing;

/// <summary>
/// Reads and writes licence files: <c>{ "license": { ... }, "signature": "base64" }</c>.
/// The signature covers <see cref="PayloadBytes"/>, the licence serialized in a fixed (canonical) form,
/// so re-formatting the file does not break it but changing any value does.
/// </summary>
public static class LicenseCodec
{
    private static readonly JsonSerializerOptions Canonical = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions Pretty = new(Canonical) { WriteIndented = true };

    public static byte[] PayloadBytes(LicenseData license) =>
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(Normalise(license), Canonical));

    public static string Write(SignedLicense signed) =>
        JsonSerializer.Serialize(new FileShape(Normalise(signed.License), Convert.ToBase64String(signed.Signature)), Pretty);

    /// <summary>Parses a licence file. Throws <see cref="FormatException"/> when it is not one.</summary>
    public static SignedLicense Read(string text)
    {
        FileShape? shape;
        try
        {
            shape = JsonSerializer.Deserialize<FileShape>(text.Trim().TrimStart('\uFEFF'), Canonical);
        }
        catch (JsonException ex)
        {
            throw new FormatException("This is not a SchoolMS licence file.", ex);
        }
        if (shape?.License is null || string.IsNullOrWhiteSpace(shape.Signature))
            throw new FormatException("This is not a SchoolMS licence file.");
        byte[] signature;
        try
        {
            signature = Convert.FromBase64String(shape.Signature);
        }
        catch (FormatException ex)
        {
            throw new FormatException("The licence signature is damaged.", ex);
        }
        return new SignedLicense(Normalise(shape.License), signature);
    }

    private static LicenseData Normalise(LicenseData l) => l with
    {
        SchoolName = l.SchoolName?.Trim() ?? "",
        MachineId = MachineId.Normalise(l.MachineId),
        Edition = l.Edition?.Trim() ?? "",
        Features = (l.Features ?? []).Select(f => f.Trim()).Where(f => f.Length > 0).ToArray(),
    };

    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    private sealed record FileShape(
        [property: JsonPropertyName("license")] LicenseData License,
        [property: JsonPropertyName("signature")] string Signature);
}
