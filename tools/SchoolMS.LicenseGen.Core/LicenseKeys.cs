using System.Security.Cryptography;
using SchoolMS.Licensing;

namespace SchoolMS.LicenseGen.Core;

/// <summary>An ECDSA P-256 key pair in PEM form. The private half signs licences; the public half is built into SchoolMS.</summary>
public sealed record KeyPair(string PrivatePem, string PublicPem)
{
    /// <summary>Same fingerprint SchoolMS shows on its Licence page, so the two can be compared.</summary>
    public string KeyId => LicenseVerifier.KeyId(PublicPem) ?? "?";
}

public static class LicenseKeys
{
    public static KeyPair Create()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return new KeyPair(key.ExportPkcs8PrivateKeyPem(), key.ExportSubjectPublicKeyInfoPem());
    }

    /// <summary>Loads a private key and derives its public key. Throws <see cref="ArgumentException"/> for anything else.</summary>
    public static KeyPair Load(string privatePem)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportFromPem(privatePem);
            if (key.KeySize != 256) throw new ArgumentException("This is not an ECDSA P-256 key.");
            // Exporting the private part fails for a public-only key.
            var pkcs8 = key.ExportPkcs8PrivateKeyPem();
            return new KeyPair(pkcs8, key.ExportSubjectPublicKeyInfoPem());
        }
        catch (CryptographicException ex)
        {
            throw new ArgumentException("The file is not a SchoolMS private key (" + ex.Message.TrimEnd('.') + ").", ex);
        }
    }

    public static KeyPair LoadFile(string path) => Load(File.ReadAllText(path));

    /// <summary>Saves the private key. Refuses to overwrite a key or to write inside a git repository.</summary>
    public static void SavePrivateKey(string path, KeyPair pair)
    {
        var full = Path.GetFullPath(path);
        if (IsInsideGitRepository(full))
            throw new ArgumentException($"Refusing to save the private key inside a source-code folder ({full}). Choose a private folder, for example on a USB drive.");
        if (File.Exists(full))
            throw new ArgumentException($"{full} already exists. A new key would stop all existing licences from working; choose another file name.");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, pair.PrivatePem);
    }

    public static bool IsInsideGitRepository(string path)
    {
        for (var dir = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(path))!); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, ".git")) || File.Exists(Path.Combine(dir.FullName, ".git"))) return true;
        return false;
    }
}
