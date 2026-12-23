using System.Diagnostics;
using System.Text.RegularExpressions;

namespace SchoolMS.LicenseGen.Core;

/// <summary>What the Build installer tab fills in.</summary>
public sealed record InstallerOptions
{
    /// <summary>The SchoolMS source folder (with SchoolMS.sln).</summary>
    public required string RepositoryRoot { get; init; }
    public required string Version { get; init; }
    /// <summary>The vendor's public key, embedded in the build so it accepts the vendor's licences.</summary>
    public required KeyPair Key { get; init; }
    /// <summary>Where the setup .exe goes.</summary>
    public required string OutputDirectory { get; init; }
    /// <summary>The school's licence to put inside the installer (activated from the first start). Null: 15-day trial.</summary>
    public IssuedLicense? License { get; init; }
    /// <summary>The PostgreSQL 16 Windows installer; copied into installer\redist when it is not there yet.</summary>
    public string? PostgresInstaller { get; init; }
    public string IsccPath { get; init; } = InstallerBuilder.DefaultIscc();
    public bool RunTests { get; init; }
}

/// <summary>One command of the build, shown in the log before it runs.</summary>
public sealed record BuildStep(string Title, string FileName, IReadOnlyList<string> Arguments, string WorkingDirectory);

/// <summary>
/// Builds a school installer, like the POS License Manager: (tests) → release build with the vendor's key embedded and
/// obfuscated (build\publish.ps1) → Inno Setup, optionally with the school's licence inside. The steps are plain
/// commands, so they are logged and unit-tested without running them.
/// </summary>
public static class InstallerBuilder
{
    public const string PostgresFileName = "postgresql-16-windows-x64.exe";
    public const string PostgresDownloadPage = "https://www.enterprisedb.com/downloads/postgres-postgresql-downloads";

    public static string RedistPostgres(string repositoryRoot) => Path.Combine(repositoryRoot, "installer", "redist", PostgresFileName);

    /// <summary>ISCC.exe of Inno Setup 6 (or 7): Program Files, Program Files (x86) or the per-user install.</summary>
    public static string DefaultIscc()
    {
        var candidates =
            (from root in new[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
                }
             from version in new[] { "Inno Setup 6", "Inno Setup 7" }
             select Path.Combine(root, version, "ISCC.exe")).ToList();
        return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
    }

    /// <summary>Why the installer cannot be built, in plain words (empty when it can).</summary>
    public static IReadOnlyList<string> Validate(InstallerOptions o)
    {
        var p = new List<string>();
        if (AppProjectKey.FindRepository(o.RepositoryRoot) is null)
            p.Add($"SchoolMS source folder not found: {o.RepositoryRoot} (it must contain SchoolMS.sln). Choose it on the Signing key tab.");
        if (!Regex.IsMatch(o.Version, @"^\d+\.\d+\.\d+$")) p.Add("Version must look like 1.2.3.");
        if (!File.Exists(o.IsccPath)) p.Add("Inno Setup 6 is not installed (ISCC.exe not found). Install it once from jrsoftware.org/isdl.php.");
        var pgInRepo = File.Exists(RedistPostgres(o.RepositoryRoot));
        if (!string.IsNullOrWhiteSpace(o.PostgresInstaller) && !File.Exists(o.PostgresInstaller))
            p.Add($"PostgreSQL installer not found: {o.PostgresInstaller}");
        else if (string.IsNullOrWhiteSpace(o.PostgresInstaller) && !pgInRepo)
            p.Add("Choose the PostgreSQL 16 Windows x86-64 installer (download it once from EnterpriseDB). It is packed inside, so schools need no internet.");
        else if (!string.IsNullOrWhiteSpace(o.PostgresInstaller) && !o.PostgresInstaller.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            p.Add("The PostgreSQL installer must be the Windows .exe (postgresql-16.x-windows-x64.exe).");
        if (o.License is { } l && l.KeyId is { } id && id != o.Key.KeyId)
            p.Add($"That licence was signed with an older key ({id}); this installer accepts only your current key ({o.Key.KeyId}). Issue it again.");
        return p;
    }

    /// <summary>Setup file name suffix for a school's installer, e.g. "-iqra-public-school".</summary>
    public static string Suffix(IssuedLicense? license)
    {
        if (license is null) return "";
        var file = LicenseIssuer.SuggestedFileName(license.License); // iqra-public-school-2027-12-31.lic
        return "-" + file[..^"-yyyy-MM-dd.lic".Length];
    }

    public static string PublicKeyFile(InstallerOptions o) => Path.Combine(o.RepositoryRoot, "publish", "vendor-public.pem");
    public static string LicenseFile(InstallerOptions o) => Path.Combine(o.RepositoryRoot, "publish", "school-license.lic");

    public static IReadOnlyList<BuildStep> Plan(InstallerOptions o)
    {
        var root = o.RepositoryRoot;
        var steps = new List<BuildStep>();
        if (o.RunTests)
            steps.Add(new("Run tests", "dotnet", ["test", Path.Combine(root, "SchoolMS.sln"), "-c", "Release"], root));
        // Windows PowerShell 5.1 is on every Windows 10/11 PC; publish.ps1 runs on it.
        steps.Add(new("Build SchoolMS (release, obfuscated, your key)", "powershell.exe",
            ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(root, "build", "publish.ps1"), "-Version", o.Version, "-PublicKeyFile", PublicKeyFile(o)], root));
        var iscc = new List<string> { $"/DAppVersion={o.Version}", $"/O{Path.GetFullPath(o.OutputDirectory)}" };
        if (o.License is { } l)
        {
            iscc.Add($"/DLicenseFile={LicenseFile(o)}");
            iscc.Add($"/DOutputSuffix={Suffix(l)}");
            // A double quote would end the preprocessor string.
            iscc.Add($"/DSchoolName={l.License.SchoolName.Replace("\"", "", StringComparison.Ordinal).Trim()}");
        }
        iscc.Add(Path.Combine(root, "installer", "setup.iss"));
        steps.Add(new("Make the installer (Inno Setup)", o.IsccPath, iscc, Path.Combine(root, "installer")));
        return steps;
    }

    /// <summary>Runs the plan, logging every line. Returns the path of the new setup .exe.</summary>
    public static async Task<string> BuildAsync(InstallerOptions o, Action<string> log, CancellationToken ct = default)
    {
        var problems = Validate(o);
        if (problems.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, problems));

        var redist = RedistPostgres(o.RepositoryRoot);
        if (!string.IsNullOrWhiteSpace(o.PostgresInstaller) && !SamePath(o.PostgresInstaller, redist))
        {
            log($"Copying PostgreSQL installer to {redist}");
            Directory.CreateDirectory(Path.GetDirectoryName(redist)!);
            File.Copy(o.PostgresInstaller, redist, overwrite: true);
        }
        Directory.CreateDirectory(Path.Combine(o.RepositoryRoot, "publish"));
        await File.WriteAllTextAsync(PublicKeyFile(o), o.Key.PublicPem + Environment.NewLine, ct);
        if (o.License is { } l) await File.WriteAllTextAsync(LicenseFile(o), l.Text, ct);
        Directory.CreateDirectory(o.OutputDirectory);
        var started = DateTime.UtcNow.AddSeconds(-2);

        try
        {
            foreach (var step in Plan(o))
            {
                log("");
                log($"=== {step.Title} ===");
                log($"> {step.FileName} {string.Join(' ', step.Arguments.Select(a => a.Contains(' ', StringComparison.Ordinal) ? $"\"{a}\"" : a))}");
                var code = await RunAsync(step, log, ct);
                if (code != 0) throw new InvalidOperationException($"{step.Title} failed (exit code {code}). See the log above.");
            }
        }
        finally
        {
            // The licence copy is only needed while Inno Setup runs.
            if (File.Exists(LicenseFile(o))) File.Delete(LicenseFile(o));
        }

        var setup = new DirectoryInfo(o.OutputDirectory).GetFiles($"SchoolMS-Setup-{o.Version}{Suffix(o.License)}.exe")
                        .FirstOrDefault(f => f.LastWriteTimeUtc >= started)
                    ?? throw new InvalidOperationException("Inno Setup finished but the setup file was not found.");
        log("");
        log($"Installer ready: {setup.FullName} ({setup.Length / 1024d / 1024d:N0} MB)");
        return setup.FullName;
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private static async Task<int> RunAsync(BuildStep step, Action<string> log, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(step.FileName)
        {
            WorkingDirectory = step.WorkingDirectory, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true,
        };
        foreach (var a in step.Arguments) psi.ArgumentList.Add(a);
        psi.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        psi.Environment["DOTNET_NOLOGO"] = "1";
        using var p = new Process { StartInfo = psi };
        p.OutputDataReceived += (_, e) => { if (e.Data is not null) log(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data is not null) log(e.Data); };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        await using var _ = ct.Register(() => { try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } });
        await p.WaitForExitAsync(ct);
        return p.ExitCode;
    }
}
