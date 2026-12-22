using System.Reflection;
using System.Security.Cryptography;

namespace SchoolMS.Licensing;

/// <summary>Overrides the embedded public key. Only tests register one; the app always uses the key built into SchoolMS.Licensing.</summary>
public sealed record LicensePublicKey(string Pem);

/// <summary>Checks licence signatures with the vendor's PUBLIC key. The private key never ships.</summary>
public static class LicenseVerifier
{
    private static readonly Lazy<string> EmbeddedKey = new(() =>
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("SchoolMS.Licensing.public.pem")
            ?? throw new InvalidOperationException("The licence public key is missing from the build.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    /// <summary>The public key built into the app (src/SchoolMS.Licensing/Keys/public.pem).</summary>
    public static string PublicKeyPem => EmbeddedKey.Value;

    /// <summary>
    /// A short fingerprint of a public key (e.g. "3F2A-91C0-7B4E-D215"). The licence generator shows the same ID,
    /// so the vendor can check that an installed copy was built with their key. Null if the text is not a key.
    /// </summary>
    public static string? KeyId(string publicKeyPem)
    {
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(publicKeyPem);
            var hash = SHA256.HashData(ecdsa.ExportSubjectPublicKeyInfo());
            var hex = Convert.ToHexString(hash, 0, 8);
            return $"{hex[..4]}-{hex[4..8]}-{hex[8..12]}-{hex[12..]}";
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Fingerprint of the key built into this copy of SchoolMS.</summary>
    public static string EmbeddedKeyId => KeyId(PublicKeyPem) ?? "?";

    public static bool IsSignatureValid(SignedLicense signed, string? publicKeyPem = null)
    {
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(publicKeyPem ?? PublicKeyPem);
            return ecdsa.VerifyData(LicenseCodec.PayloadBytes(signed.License), signed.Signature, HashAlgorithmName.SHA256);
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            return false;
        }
    }
}
