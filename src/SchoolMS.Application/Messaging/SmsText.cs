using System.Text.RegularExpressions;

namespace SchoolMS.Application.Messaging;

/// <summary>Placeholder rendering, SMS length rules and mobile formatting (pure, unit-tested).</summary>
public static partial class SmsText
{
    /// <summary>Placeholders a template can use. Shown as hints in the template editor.</summary>
    public static readonly string[] Placeholders =
        ["StudentName", "FatherName", "Class", "AdmissionNo", "Date", "Status", "Amount", "DueDate", "Months", "SchoolName", "SchoolPhone"];

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex PlaceholderRegex();

    /// <summary>Replaces {Name} placeholders (case-insensitive). Unknown placeholders are left as they are.</summary>
    public static string Render(string template, IReadOnlyDictionary<string, string?> values)
    {
        var map = new Dictionary<string, string?>(values, StringComparer.OrdinalIgnoreCase);
        return PlaceholderRegex().Replace(template, m => map.TryGetValue(m.Groups[1].Value, out var v) ? v ?? "" : m.Value).Trim();
    }

    /// <summary>Placeholders used in the text that are not in <see cref="Placeholders"/>.</summary>
    public static IReadOnlyList<string> UnknownPlaceholders(string template) =>
        PlaceholderRegex().Matches(template).Select(m => m.Groups[1].Value)
            .Where(p => !Placeholders.Contains(p, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    // GSM 03.38 basic set plus the extension table (extension characters take two units).
    private const string GsmBasic = "@£$¥èéùìòÇ\nØø\rÅåΔ_ΦΓΛΩΠΨΣΘΞÆæßÉ !\"#¤%&'()*+,-./0123456789:;<=>?¡ABCDEFGHIJKLMNOPQRSTUVWXYZÄÖÑÜ§¿abcdefghijklmnopqrstuvwxyzäöñüà";
    private const string GsmExtended = "^{}\\[~]|€\f";

    public static bool IsGsm(string text) => text.All(c => GsmBasic.Contains(c) || GsmExtended.Contains(c));

    /// <summary>
    /// Number of SMS parts: GSM text is 160 units (153 per part when split); anything else (e.g. Urdu)
    /// is Unicode at 70 characters (67 per part).
    /// </summary>
    public static (int Units, int Parts, bool Unicode) Measure(string text)
    {
        if (string.IsNullOrEmpty(text)) return (0, 0, false);
        if (IsGsm(text))
        {
            var units = text.Sum(c => GsmExtended.Contains(c) ? 2 : 1);
            return (units, units <= 160 ? 1 : (int)Math.Ceiling(units / 153.0), false);
        }
        var chars = text.EnumerateRunes().Sum(r => r.Utf16SequenceLength);
        return (chars, chars <= 70 ? 1 : (int)Math.Ceiling(chars / 67.0), true);
    }

    /// <summary>A valid Pakistani mobile normalised to 03001234567, or null.</summary>
    public static string? Mobile(string? input)
    {
        var m = Common.Validation.NormaliseMobile(input);
        return m is { Length: 11 } && m.StartsWith("03", StringComparison.Ordinal) ? m : null;
    }

    /// <summary>03001234567 → 923001234567.</summary>
    public static string International(string mobile) => mobile.StartsWith('0') ? "92" + mobile[1..] : mobile;
}
