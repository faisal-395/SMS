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
