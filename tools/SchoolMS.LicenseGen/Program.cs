using System.Globalization;
using System.Security.Cryptography;
using SchoolMS.Licensing;

// SchoolMS licence generator. Vendor-only: NEVER ship this tool or the private key to schools.
//
//   licensegen keygen --private D:\secure\schoolms-private.pem [--public src\SchoolMS.Licensing\Keys\public.pem]
//   licensegen --school "ABC School" --machine 7K2M-QX9D-4HTR-B8NW --expires 2027-12-31 --max-students 800 --key D:\secure\schoolms-private.pem
//              [--edition Standard] [--features sms,payroll] [--issued 2026-12-18] [--out abc-school.lic]
//   licensegen verify --file abc-school.lic [--public public.pem]

return LicenseGen.Run(args);

internal static class LicenseGen
{
    public static int Run(string[] args)
    {
        try
        {
            var command = args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal) ? args[0] : "issue";
            var options = ParseOptions(command == "issue" ? args : args[1..]);
            return command switch
            {
                "keygen" => KeyGen(options),
                "issue" => Issue(options),
                "verify" => Verify(options),
                _ => Usage($"Unknown command '{command}'."),
            };
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or CryptographicException or FormatException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Error: " + ex.Message);
            return 1;
        }
    }

    private static int KeyGen(Dictionary<string, string> o)
    {
        var privatePath = Path.GetFullPath(Required(o, "private"));
        if (InsideGitRepository(privatePath))
            throw new ArgumentException($"Refusing to write the private key inside a git repository ({privatePath}). Keep it outside the source tree.");
        if (File.Exists(privatePath)) throw new ArgumentException($"{privatePath} already exists. Delete it first if you really want a new key (old licences will stop working).");

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Directory.CreateDirectory(Path.GetDirectoryName(privatePath)!);
        File.WriteAllText(privatePath, key.ExportPkcs8PrivateKeyPem());
        var publicPem = key.ExportSubjectPublicKeyInfoPem();
        if (o.TryGetValue("public", out var publicPath))
        {
            File.WriteAllText(publicPath, publicPem + Environment.NewLine);
            Console.WriteLine($"Public key written to {Path.GetFullPath(publicPath)}");
        }
        else
        {
            Console.WriteLine(publicPem);
        }
        Console.WriteLine($"Private key written to {privatePath}. Back it up somewhere safe: without it you cannot issue licences.");
        Console.WriteLine("Put the public key in src/SchoolMS.Licensing/Keys/public.pem and rebuild the app.");
        return 0;
    }

    private static int Issue(Dictionary<string, string> o)
    {
        var school = Required(o, "school");
        var machine = MachineId.Normalise(Required(o, "machine"));
        if (machine.Replace("-", "").Length != 16) throw new ArgumentException("--machine must be the 16-character code shown on the Activation page (e.g. 7K2M-QX9D-4HTR-B8NW).");
        var expires = Date(Required(o, "expires"), "--expires");
        var issued = o.TryGetValue("issued", out var i) ? Date(i, "--issued") : DateOnly.FromDateTime(DateTime.Today);
        if (expires <= issued) throw new ArgumentException("--expires must be after the issue date.");
        if (!int.TryParse(Required(o, "max-students"), out var max) || max <= 0) throw new ArgumentException("--max-students must be a positive number.");
        var features = o.TryGetValue("features", out var f) ? f.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];
        var license = new LicenseData(school, machine, o.GetValueOrDefault("edition") ?? "Standard", max, issued, expires, features);

        using var key = ECDsa.Create();
        key.ImportFromPem(File.ReadAllText(Required(o, "key")));
        if (key.KeySize != 256) throw new ArgumentException("The key is not an ECDSA P-256 key.");
        var signed = new SignedLicense(license, key.SignData(LicenseCodec.PayloadBytes(license), HashAlgorithmName.SHA256));

        var output = o.GetValueOrDefault("out") ?? Slug(school) + ".lic";
        File.WriteAllText(output, LicenseCodec.Write(signed));
        Console.WriteLine($"Licence for {school} ({machine}), {max} students, valid until {expires:dd MMM yyyy}: {Path.GetFullPath(output)}");
        return 0;
    }

    private static int Verify(Dictionary<string, string> o)
    {
        var signed = LicenseCodec.Read(File.ReadAllText(Required(o, "file")));
        var publicPem = o.TryGetValue("public", out var p) ? File.ReadAllText(p) : null;
        var ok = LicenseVerifier.IsSignatureValid(signed, publicPem);
        var l = signed.License;
        Console.WriteLine($"{l.SchoolName} · {l.MachineId} · {l.Edition} · {l.MaxStudents} students · {l.IssuedAt:yyyy-MM-dd} → {l.ExpiresAt:yyyy-MM-dd}");
        Console.WriteLine(ok ? "Signature: valid" : "Signature: INVALID");
        return ok ? 0 : 2;
    }

    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var n = 0; n < args.Length; n++)
        {
            if (!args[n].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"Unexpected argument '{args[n]}'.");
            if (n + 1 >= args.Length) throw new ArgumentException($"{args[n]} needs a value.");
            options[args[n][2..]] = args[++n];
        }
        return options;
    }

    private static string Required(Dictionary<string, string> o, string name) =>
        o.TryGetValue(name, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : throw new ArgumentException($"--{name} is required.");

    private static DateOnly Date(string text, string name) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : throw new ArgumentException($"{name} must be a date like 2027-12-31.");

    private static string Slug(string s) => new string(s.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');

    private static bool InsideGitRepository(string path)
    {
        for (var dir = new DirectoryInfo(Path.GetDirectoryName(path)!); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, ".git"))) return true;
        return false;
    }

    private static int Usage(string error)
    {
        Console.Error.WriteLine(error);
        Console.Error.WriteLine("Usage: licensegen keygen --private <path> [--public <path>]");
        Console.Error.WriteLine("       licensegen --school <name> --machine <id> --expires yyyy-MM-dd --max-students <n> --key <private.pem> [--edition X] [--features a,b] [--out file]");
        Console.Error.WriteLine("       licensegen verify --file <file.lic> [--public <public.pem>]");
        return 1;
    }
}
