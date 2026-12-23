using System.Globalization;
using System.Security.Cryptography;
using SchoolMS.Licensing;

namespace SchoolMS.LicenseGen.Core;

/// <summary>What the vendor fills in to issue a licence.</summary>
public sealed class LicenseRequest
{
    public string SchoolName { get; set; } = "";
    /// <summary>Ticked modules (<see cref="LicenseModules"/>); the package name is worked out from them.</summary>
    public IReadOnlyList<string> Modules { get; set; } = [];
    public int MaxStudents { get; set; } = 500;
    public DateOnly IssuedAt { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly ExpiresAt { get; set; } = DateOnly.FromDateTime(DateTime.Today).AddYears(1).AddDays(-1);

    /// <summary>Basic / Standard / Pro, or Custom. Signed into the licence as its edition.</summary>
    public string Package => LicensePackages.Matching(CleanModules);

    public IReadOnlyList<string> CleanModules =>
        Modules.Select(m => m.Trim().ToLowerInvariant()).Where(LicenseModules.All.Contains).Distinct().OrderBy(m => LicenseModules.All.ToList().IndexOf(m)).ToList();

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(SchoolName)) errors.Add("Enter the school name.");
        else if (SchoolName.Trim().Length > 200) errors.Add("The school name is too long.");
        var unknown = Modules.Select(m => m.Trim().ToLowerInvariant()).Where(m => m.Length > 0 && !LicenseModules.All.Contains(m)).ToList();
        if (unknown.Count > 0) errors.Add($"Unknown module(s): {string.Join(", ", unknown)}. Known: {string.Join(", ", LicenseModules.All)}.");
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

        var license = new LicenseData(request.SchoolName.Trim(), request.Package, request.MaxStudents,
            request.IssuedAt, request.ExpiresAt, request.CleanModules);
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
        var slug = new string(license.SchoolName.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray());
        while (slug.Contains("--", StringComparison.Ordinal)) slug = slug.Replace("--", "-", StringComparison.Ordinal);
        slug = slug.Trim('-');
        return $"{(slug.Length == 0 ? "school" : slug)}-{license.ExpiresAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.lic";
    }

    /// <summary>Modules in words, e.g. "Student attendance, Exams & result cards" (or "core only").</summary>
    public static string ModulesText(IEnumerable<string> modules)
    {
        var list = modules.Select(LicenseModules.DisplayName).ToList();
        return list.Count == 0 ? "core only (students, fees, staff, backups)" : string.Join(", ", list);
    }

    /// <summary>A message to paste into WhatsApp or an email, sent together with the .lic file.</summary>
    public static string Message(LicenseData l, string? contactName = null) => $"""
        Assalam-o-Alaikum{(string.IsNullOrWhiteSpace(contactName) ? "" : " " + contactName.Trim())},

        Your SchoolMS licence for {l.SchoolName} is ready.
        Package: {l.Edition}
        Modules: {ModulesText(l.Features)}
        Students allowed: {l.MaxStudents.ToString("#,0", CultureInfo.InvariantCulture)}
        Valid until: {l.ExpiresAt.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)}

        To activate: open SchoolMS → Administration → Licence, click "Choose licence file" and pick the attached .lic file
        (or paste the licence text into the box), then click Activate. If we gave you an installer made for your school,
        the licence is already inside it.
        """;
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
