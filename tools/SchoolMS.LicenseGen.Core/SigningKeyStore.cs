using System.Security.Cryptography;
using System.Text;
using SchoolMS.Licensing;

namespace SchoolMS.LicenseGen.Core;

/// <summary>
/// The vendor's signing key, kept in the data folder and protected for this Windows user (no passphrase).
/// It is created automatically the first time. "Back up key" saves a plain copy to move to another PC, where
/// "Import key backup" loads it.
/// </summary>
public sealed class SigningKeyStore(VendorPaths paths)
{
    public bool Exists => File.Exists(paths.ProtectedKey) && File.Exists(paths.PublicKey);

    /// <summary>Loads the key, creating one the first time.</summary>
    public KeyPair EnsureKey()
    {
        if (Exists) return Load();
        var pair = LicenseKeys.Create();
        Save(pair);
        return pair;
    }

    public KeyPair Load()
    {
        byte[] pem;
        try
        {
            pem = KeyProtector.Unprotect(File.ReadAllBytes(paths.ProtectedKey));
        }
        catch (CryptographicException ex)
        {
            throw new UnauthorizedAccessException(
                "The signing key belongs to another Windows user or PC. Import your key backup (Signing key → Import key backup…).", ex);
        }
        return LicenseKeys.Load(Encoding.UTF8.GetString(pem));
    }

    /// <summary>Saves the private key as a plain PEM file (keep it on a USB drive; import it on a new PC).</summary>
    public void Backup(string file)
    {
        if (LicenseKeys.IsInsideGitRepository(file))
            throw new ArgumentException("Do not save the key backup inside a source-code folder: it could end up on GitHub. Choose a USB drive or a private folder.");
        File.WriteAllText(file, Load().PrivatePem);
    }

    /// <summary>Replaces the key with one from a backup. The replaced key is kept in the history folder.</summary>
    public KeyPair Import(string privatePem)
    {
        var pair = LicenseKeys.Load(privatePem);
        if (Exists && Load().KeyId == pair.KeyId) return pair;
        Archive();
        Save(pair);
        return pair;
    }

    /// <summary>A brand-new key. SchoolMS must be rebuilt with its public key; the old key is kept in the history folder.</summary>
    public KeyPair CreateNew()
    {
        Archive();
        var pair = LicenseKeys.Create();
        Save(pair);
        return pair;
    }

    private void Save(KeyPair pair)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(paths.ProtectedKey)!);
        File.WriteAllBytes(paths.ProtectedKey, KeyProtector.Protect(Encoding.UTF8.GetBytes(pair.PrivatePem)));
        File.WriteAllText(paths.PublicKey, pair.PublicPem + Environment.NewLine);
    }

    private void Archive()
    {
        if (!Exists) return;
        Directory.CreateDirectory(paths.KeyHistory);
        var id = LicenseVerifier.KeyId(File.ReadAllText(paths.PublicKey)) ?? "unknown";
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        File.Copy(paths.ProtectedKey, Path.Combine(paths.KeyHistory, $"{stamp}-{id}.dat"), overwrite: true);
        File.Copy(paths.PublicKey, Path.Combine(paths.KeyHistory, $"{stamp}-{id}.pem"), overwrite: true);
    }
}

/// <summary>The SchoolMS source folder's copy of the public key (src/SchoolMS.Licensing/Keys/public.pem).</summary>
public static class AppProjectKey
{
    public static string PublicKeyPath(string repositoryRoot) => Path.Combine(repositoryRoot, "src", "SchoolMS.Licensing", "Keys", "public.pem");

    /// <summary>The SchoolMS source folder at or above <paramref name="folder"/> (the one with SchoolMS.sln), or null.</summary>
    public static string? FindRepository(string? folder)
    {
        for (var dir = string.IsNullOrWhiteSpace(folder) ? null : new DirectoryInfo(folder); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "SchoolMS.sln")) && Directory.Exists(Path.Combine(dir.FullName, "src", "SchoolMS.Licensing")))
                return dir.FullName;
        return null;
    }

    /// <summary>Key ID of the public key in the source folder, or null if there is none.</summary>
    public static string? KeyIdIn(string repositoryRoot)
    {
        var path = PublicKeyPath(repositoryRoot);
        return File.Exists(path) ? LicenseVerifier.KeyId(File.ReadAllText(path)) : null;
    }

    /// <summary>Writes the public key into the SchoolMS source; rebuild SchoolMS afterwards. Never writes the private key.</summary>
    public static void Write(string repositoryRoot, KeyPair key)
    {
        var path = PublicKeyPath(repositoryRoot);
        if (!Directory.Exists(Path.GetDirectoryName(path))) throw new DirectoryNotFoundException($"Not the SchoolMS source folder (no src\\SchoolMS.Licensing\\Keys): {repositoryRoot}");
        File.WriteAllText(path, key.PublicPem + Environment.NewLine);
    }
}
