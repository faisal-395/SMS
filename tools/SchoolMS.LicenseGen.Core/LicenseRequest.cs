using System.Security.Cryptography;
using SchoolMS.Licensing;

namespace SchoolMS.LicenseGen.Core;

/// <summary>What the vendor fills in to issue a licence.</summary>
public sealed class LicenseRequest
{
    public string SchoolName { get; set; } = "";
    public string MachineId { get; set; } = "";
    public string Edition { get; set; } = "Standard";
    public int MaxStudents { get; set; } = 500;
    public DateOnly IssuedAt { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly ExpiresAt { get; set; } = DateOnly.FromDateTime(DateTime.Today).AddYears(1);
    public IReadOnlyList<string> Features { get; set; } = [];

    /// <summary>The ID as SchoolMS shows it ("7K2M-QX9D-4HTR-B8NW"), however it was typed or pasted (spaces, lower case, O for 0).</summary>
    public string NormalisedMachineId => FormatMachineId(MachineId);

    public static string FormatMachineId(string? text)
    {
        var raw = SchoolMS.Licensing.MachineId.Normalise(new string((text ?? "").Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray()));
        return raw.Length == 16 ? string.Join("-", Enumerable.Range(0, 4).Select(i => raw.Substring(i * 4, 4))) : raw;
    }

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(SchoolName)) errors.Add("Enter the school name.");
        else if (SchoolName.Trim().Length > 200) errors.Add("The school name is too long.");
        var id = NormalisedMachineId.Replace("-", "", StringComparison.Ordinal);
        if (id.Length != 16 || !id.All(char.IsLetterOrDigit))
            errors.Add("The machine ID must be the 16-character code shown on the school's Activation page, e.g. 7K2M-QX9D-4HTR-B8NW.");
        if (string.IsNullOrWhiteSpace(Edition)) errors.Add("Choose an edition.");
        if (MaxStudents is < 1 or > 100_000) errors.Add("Maximum students must be between 1 and 100,000.");
        if (ExpiresAt <= IssuedAt) errors.Add("The expiry date must be after the issue date.");
        return errors;
    }
}

public static class LicenseIssuer
{
    public static SignedLicense Issue(LicenseRequest request, KeyPair key)
    {
        var errors = request.Validate();
        if (errors.Count > 0) throw new ArgumentException(string.Join(Environment.NewLine, errors));

        var license = new LicenseData(request.SchoolName.Trim(), request.NormalisedMachineId, request.Edition.Trim(), request.MaxStudents,
            request.IssuedAt, request.ExpiresAt,
            request.Features.Select(f => f.Trim()).Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        using var ecdsa = ECDsa.Create();
        ecdsa.ImportFromPem(key.PrivatePem);
        var signed = new SignedLicense(license, ecdsa.SignData(LicenseCodec.PayloadBytes(license), HashAlgorithmName.SHA256));
        // Never hand out a file that would not verify.
        if (!LicenseVerifier.IsSignatureValid(signed, key.PublicPem)) throw new InvalidOperationException("The new licence failed its own check.");
        return signed;
    }

    /// <summary>e.g. "iqra-public-school-2027-12-31.lic".</summary>
    public static string SuggestedFileName(LicenseData license)
    {
        var slug = new string(license.SchoolName.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray());
        while (slug.Contains("--", StringComparison.Ordinal)) slug = slug.Replace("--", "-", StringComparison.Ordinal);
        slug = slug.Trim('-');
        return $"{(slug.Length == 0 ? "school" : slug)}-{license.ExpiresAt:yyyy-MM-dd}.lic";
    }
}

/// <summary>Result of checking a licence file against a public key.</summary>
public sealed record LicenseCheck(LicenseData? License, bool SignatureValid, string? Error);

public static class LicenseChecker
{
    public static LicenseCheck Check(string licenseText, string publicPem)
    {
        try
        {
            var signed = LicenseCodec.Read(licenseText);
            return new LicenseCheck(signed.License, LicenseVerifier.IsSignatureValid(signed, publicPem), null);
        }
        catch (FormatException ex)
        {
            return new LicenseCheck(null, false, ex.Message);
        }
    }
}
