using System.Globalization;

namespace SchoolMS.Application.Common;

public static class Money
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");

    /// <summary>Formats as "Rs 12,500" (decimals shown only when non-zero).</summary>
    public static string Format(decimal amount)
    {
        var sign = amount < 0 ? "-" : "";
        var abs = Math.Abs(amount);
        var text = abs == decimal.Truncate(abs) ? abs.ToString("#,0", Culture) : abs.ToString("#,0.00", Culture);
        return $"{sign}Rs {text}";
    }

    /// <summary>Rounds to whole rupees, half away from zero (how Pakistani schools bill).</summary>
    public static decimal Round(decimal amount) => Math.Round(amount, 0, MidpointRounding.AwayFromZero);

    private static readonly string[] Ones =
    [
        "", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve", "Thirteen",
        "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen",
    ];

    private static readonly string[] Tens = ["", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"];

    /// <summary>Whole rupees in words using lakh and crore, e.g. "Rupees One Lakh Twenty Thousand Five Hundred Only".</summary>
    public static string InWords(decimal amount)
    {
        var n = (long)Math.Abs(Round(amount));
        if (n == 0) return "Rupees Zero Only";
        var parts = new List<string>();
        void Add(long value, string unit)
        {
            if (value > 0) parts.Add(Below100Or999(value) + (unit.Length > 0 ? " " + unit : ""));
        }
        Add(n / 10_000_000, "Crore");
        n %= 10_000_000;
        Add(n / 100_000, "Lakh");
        n %= 100_000;
        Add(n / 1000, "Thousand");
        n %= 1000;
        Add(n / 100, "Hundred");
        n %= 100;
        Add(n, "");
        return (amount < 0 ? "Minus " : "") + "Rupees " + string.Join(" ", parts) + " Only";
    }

    private static string Below100Or999(long n)
    {
        // Crore can exceed 99 (e.g. 150 crore), so allow hundreds here too.
        if (n >= 100) return $"{Ones[n / 100]} Hundred" + (n % 100 > 0 ? " " + Below100Or999(n % 100) : "");
        if (n < 20) return Ones[n];
        return Tens[n / 10] + (n % 10 > 0 ? "-" + Ones[n % 10] : "");
    }
}
