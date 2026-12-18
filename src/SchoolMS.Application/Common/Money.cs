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
}
