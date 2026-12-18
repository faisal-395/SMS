namespace SchoolMS.Web.Components.Shared;

/// <summary>
/// Categorical series colours (validated for colour-vision deficiency, light and dark steps).
/// Always assigned in this order; never cycled.
/// </summary>
public static class ChartPalette
{
    private static readonly string[] Light = ["#257de0", "#f47230", "#00b894"];
    private static readonly string[] Dark = ["#338ced", "#e76624", "#00a888"];

    public static string Series(int index, bool dark) => (dark ? Dark : Light)[index];

    /// <summary>A "nice" axis maximum (1, 2, 2.5 or 5 × 10^n) at or above the value.</summary>
    public static decimal NiceMax(decimal max)
    {
        if (max <= 0) return 1;
        var p = (decimal)Math.Pow(10, Math.Floor(Math.Log10((double)max)));
        foreach (var m in new[] { 1m, 2m, 2.5m, 5m, 10m })
            if (m * p >= max) return m * p;
        return 10 * p;
    }

    /// <summary>Compact rupees for axis ticks: 1.2M, 850K.</summary>
    public static string Compact(decimal v) => v switch
    {
        >= 1_000_000 => $"{v / 1_000_000:0.#}M",
        >= 1_000 => $"{v / 1_000:0.#}K",
        _ => v.ToString("0"),
    };
}
