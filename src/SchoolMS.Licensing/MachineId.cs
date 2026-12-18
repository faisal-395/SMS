using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace SchoolMS.Licensing;

/// <summary>
/// A short code that identifies this computer: SHA-256 of the motherboard serial, the system disk serial and
/// the Windows machine GUID, shown as 4 groups of 4 characters (e.g. <c>7K2M-QX9D-4HTR-B8NW</c>).
/// </summary>
public static class MachineId
{
    // Crockford base32: no I, L, O or U, so the code is easy to read out over the phone.
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>Formats hardware identifiers into the display code.</summary>
    public static string FromComponents(IEnumerable<string?> components)
    {
        var joined = string.Join("|", components.Select(c => (c ?? "").Trim().ToUpperInvariant()));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("SchoolMS:" + joined));
        // 80 bits → 16 base32 characters.
        var sb = new StringBuilder(19);
        ulong buffer = 0;
        var bits = 0;
        var chars = 0;
        foreach (var b in hash)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5 && chars < 16)
            {
                if (chars > 0 && chars % 4 == 0) sb.Append('-');
                sb.Append(Alphabet[(int)((buffer >> (bits - 5)) & 31)]);
                bits -= 5;
                chars++;
            }
            if (chars == 16) break;
        }
        return sb.ToString();
    }

    /// <summary>Upper-cases, trims and maps look-alike letters, so a code typed by hand still matches.</summary>
    public static string Normalise(string? id) =>
        new string((id ?? "").Trim().ToUpperInvariant().Replace('O', '0').Replace('I', '1').Replace('L', '1').ToCharArray());

    /// <summary>Reads this computer's identifiers. Retries the slow hardware query; never caches to disk.</summary>
    public static string ForThisComputer()
    {
        if (OperatingSystem.IsWindows()) return FromComponents(WindowsComponents());
        return FromComponents(UnixComponents());
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<string?> WindowsComponents()
    {
        string? guid;
        using (var key = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64)
                   .OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
        {
            guid = key?.GetValue("MachineGuid") as string;
        }
        // Motherboard serial and the serial of the disk Windows is installed on (CIM, through PowerShell).
        const string script =
            "$ErrorActionPreference='SilentlyContinue';" +
            "(Get-CimInstance Win32_BaseBoard).SerialNumber;" +
            "(Get-Partition -DriveLetter $env:SystemDrive[0] | Get-Disk).SerialNumber";
        string[] lines = [];
        for (var attempt = 0; attempt < 3 && lines.Length < 2; attempt++)
            lines = RunPowerShell(script);
        return [lines.ElementAtOrDefault(0), lines.ElementAtOrDefault(1), guid];
    }

    private static string[] RunPowerShell(string script)
    {
        try
        {
            var psi = new ProcessStartInfo("powershell.exe", ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", script])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(20_000)) { p.Kill(true); return []; }
            return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return [];
        }
    }

    private static IEnumerable<string?> UnixComponents()
    {
        static string? Read(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path).Trim() : null; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        }
        return [Read("/sys/class/dmi/id/board_serial"), Read("/sys/class/dmi/id/product_uuid"), Read("/etc/machine-id")];
    }
}
