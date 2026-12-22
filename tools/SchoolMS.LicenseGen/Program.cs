using System.Globalization;
using System.Security.Cryptography;
using SchoolMS.LicenseGen.Core;
using SchoolMS.Licensing;

// SchoolMS licence generator (command line). Vendor-only: NEVER ship this tool or the private key to schools.
// Most people use the desktop app instead (tools/SchoolMS.LicenseGen.Desktop); this one is for scripts.
//
//   licensegen keygen --private D:\keys\schoolms-private.pem [--public public.pem]
//   licensegen issue --school "ABC School" --machine 7K2M-QX9D-4HTR-B8NW --expires 2027-12-31 --max-students 800 --key D:\keys\schoolms-private.pem
//                    [--edition Standard] [--features sms,payroll] [--issued 2026-12-18] [--out abc-school.lic]
//   licensegen verify --file abc-school.lic [--public public.pem]

return LicenseGenCli.Run(args);

internal static class LicenseGenCli
{
    public static int Run(string[] args)
    {
        if (args.Length == 0 || args[0] is "help" or "-h" or "--help" or "/?") return Usage(null);
        try
        {
            var command = !args[0].StartsWith("--", StringComparison.Ordinal) ? args[0] : "issue";
            var options = ParseOptions(command == args[0] ? args[1..] : args);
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
            Console.Error.WriteLine("Run 'licensegen help' to see the commands.");
            return 1;
        }
    }

    private static int KeyGen(Dictionary<string, string> o)
    {
        var pair = LicenseKeys.Create();
        var privatePath = Path.GetFullPath(Required(o, "private"));
        LicenseKeys.SavePrivateKey(privatePath, pair);
        if (o.TryGetValue("public", out var publicPath))
        {
            File.WriteAllText(publicPath, pair.PublicPem + Environment.NewLine);
            Console.WriteLine($"Public key written to {Path.GetFullPath(publicPath)}");
        }
        else
        {
            Console.WriteLine(pair.PublicPem);
        }
        Console.WriteLine($"Private key written to {privatePath}. Back it up somewhere safe: without it you cannot issue licences.");
        Console.WriteLine($"Key ID {pair.KeyId}. Put the public key in src/SchoolMS.Licensing/Keys/public.pem and rebuild SchoolMS.");
        return 0;
    }

    private static int Issue(Dictionary<string, string> o)
    {
        var request = new LicenseRequest
        {
            SchoolName = Required(o, "school"),
            MachineId = Required(o, "machine"),
            Edition = o.GetValueOrDefault("edition") ?? "Standard",
            MaxStudents = int.TryParse(Required(o, "max-students"), out var max) ? max : 0,
            ExpiresAt = Date(Required(o, "expires"), "--expires"),
            Features = o.TryGetValue("features", out var f) ? f.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [],
        };
        if (o.TryGetValue("issued", out var i)) request.IssuedAt = Date(i, "--issued");

        var key = LicenseKeys.LoadFile(Required(o, "key"));
        var signed = LicenseIssuer.Issue(request, key);
        var output = o.GetValueOrDefault("out") ?? LicenseIssuer.SuggestedFileName(signed.License);
        File.WriteAllText(output, LicenseCodec.Write(signed));
        var l = signed.License;
        Console.WriteLine($"Licence for {l.SchoolName} ({l.MachineId}), {l.MaxStudents} students, valid until {l.ExpiresAt:dd MMM yyyy}: {Path.GetFullPath(output)}");
        return 0;
    }

    private static int Verify(Dictionary<string, string> o)
    {
        var publicPem = o.TryGetValue("public", out var p) ? File.ReadAllText(p) : LicenseVerifier.PublicKeyPem;
        var check = LicenseChecker.Check(File.ReadAllText(Required(o, "file")), publicPem);
        if (check.License is not { } l) throw new FormatException(check.Error ?? "Not a licence file.");
        Console.WriteLine($"{l.SchoolName} · {l.MachineId} · {l.Edition} · {l.MaxStudents} students · {l.IssuedAt:yyyy-MM-dd} → {l.ExpiresAt:yyyy-MM-dd}");
        Console.WriteLine(check.SignatureValid ? $"Signature: valid (key {LicenseVerifier.KeyId(publicPem)})" : "Signature: INVALID for this key");
        return check.SignatureValid ? 0 : 2;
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

    private static int Usage(string? error)
    {
        if (error is not null) Console.Error.WriteLine(error + Environment.NewLine);
        Console.WriteLine("""
            SchoolMS licence generator (command line). The desktop app does the same with a window.

              licensegen keygen --private <file.pem> [--public <public.pem>]
                  Creates your signing key (once). Keep the private key safe and out of the source folder.

              licensegen issue --school "<name>" --machine <XXXX-XXXX-XXXX-XXXX> --expires <yyyy-MM-dd>
                               --max-students <n> --key <private.pem> [--edition Standard] [--issued <yyyy-MM-dd>]
                               [--features a,b] [--out <file.lic>]
                  Signs a licence for one school PC. The machine ID is shown on the school's Activation page.

              licensegen verify --file <file.lic> [--public <public.pem>]
                  Checks a licence file (against the key built into SchoolMS unless --public is given).
            """);
        return error is null ? 0 : 1;
    }
}
