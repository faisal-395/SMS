namespace SchoolMS.LicenseGen.Core;

/// <summary>
/// Where the licence generator keeps its data (default <c>%APPDATA%\SchoolMS License Generator</c>): the signing key,
/// the register of issued licences and a copy of every .lic file. Back this folder up.
/// </summary>
public sealed record VendorPaths(string Root)
{
    public static VendorPaths Default() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "SchoolMS License Generator"));

    /// <summary>Private key, protected for this Windows user (DPAPI). No passphrase.</summary>
    public string ProtectedKey => Path.Combine(Root, "keys", "signing-key.dat");
    public string PublicKey => Path.Combine(Root, "keys", "public.pem");
    /// <summary>Keys that were replaced or imported over (private, protected), kept in case an old one is needed.</summary>
    public string KeyHistory => Path.Combine(Root, "keys", "old");
    public string Register => Path.Combine(Root, "licences.json");
    public string Licences => Path.Combine(Root, "licences");
    public string Settings => Path.Combine(Root, "settings.json");
}
