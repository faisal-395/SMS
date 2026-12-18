using SchoolMS.Application.Common;
using SchoolMS.Domain.Fees;

namespace SchoolMS.Application.Fees;

/// <summary>Pure fee rules: which heads apply in a month, discounts, sibling rule, late fine and allocation.</summary>
public static class FeeCalculator
{
    public static DateOnly MonthStart(DateOnly date) => new(date.Year, date.Month, 1);
    public static DateOnly MonthEnd(DateOnly month) => MonthStart(month).AddMonths(1).AddDays(-1);

    public static DateOnly DueDate(DateOnly month, int dueDay) =>
        new(month.Year, month.Month, Math.Clamp(dueDay, 1, DateTime.DaysInMonth(month.Year, month.Month)));

    /// <summary>Whether a recurring head is billed in <paramref name="month"/>. One-time heads are decided by the caller.</summary>
    public static bool AppliesInMonth(FeeFrequency frequency, IReadOnlyList<int> months, DateOnly month, DateOnly sessionStart) => frequency switch
    {
        FeeFrequency.Monthly => true,
        FeeFrequency.Annual => month.Month == (months.Count > 0 ? months[0] : sessionStart.Month),
        FeeFrequency.CustomMonths => months.Contains(month.Month),
        _ => false,
    };

    /// <summary>
    /// One-time heads (admission fee) are billed on the first voucher of a student admitted in this session,
    /// once the admission month has come, and never twice.
    /// </summary>
    public static bool OneTimeApplies(DateOnly admissionDate, DateOnly month, DateOnly sessionStart, bool alreadyBilled) =>
        !alreadyBilled && admissionDate >= sessionStart && MonthStart(admissionDate) <= month;

    /// <summary>Sibling percentage for the n-th child (1 = eldest) of a family.</summary>
    public static decimal SiblingPercent(int rank, FeeSettings settings) =>
        !settings.SiblingRuleEnabled || rank < 2 ? 0 : rank == 2 ? settings.SecondChildPercent : settings.ThirdChildPercent;

    public static decimal ConcessionAmount(decimal gross, ConcessionKind kind, decimal value) =>
        Money.Round(kind == ConcessionKind.Percentage ? gross * Math.Clamp(value, 0, 100) / 100m : Math.Max(0, value));

    /// <summary>Total discount on a head: concessions plus the sibling percentage, never more than the amount.</summary>
    public static decimal Discount(decimal gross, IEnumerable<(ConcessionKind Kind, decimal Value)> concessions, decimal siblingPercent)
    {
        var total = concessions.Sum(c => ConcessionAmount(gross, c.Kind, c.Value));
        if (siblingPercent > 0) total += ConcessionAmount(gross, ConcessionKind.Percentage, siblingPercent);
        return Math.Min(gross, total);
    }

    /// <summary>Late fine for a voucher paid on <paramref name="paidOn"/>.</summary>
    public static decimal LateFine(FeeSettings settings, DateOnly dueDate, DateOnly paidOn)
    {
        if (paidOn <= dueDate || settings.LateFineKind == LateFineKind.None || settings.LateFineAmount <= 0) return 0;
        if (settings.LateFineKind == LateFineKind.Fixed) return Money.Round(settings.LateFineAmount);
        var days = paidOn.DayNumber - dueDate.DayNumber;
        var fine = settings.LateFineAmount * days;
        return Money.Round(settings.LateFineCap > 0 ? Math.Min(fine, settings.LateFineCap) : fine);
    }

    /// <summary>The fine printed as "amount after due date" (fixed fine, or the cap for per-day fines).</summary>
    public static decimal PrintedFine(FeeSettings settings) => settings.LateFineKind switch
    {
        LateFineKind.Fixed => settings.LateFineAmount,
        LateFineKind.PerDay => settings.LateFineCap,
        _ => 0,
    };

    public sealed record DueLine(Guid LineId, DateOnly Month, int SortOrder, decimal Balance);

    /// <summary>Allocates a payment to dues, oldest month first, then line order. Returns line → amount.</summary>
    public static IReadOnlyList<(Guid LineId, decimal Amount)> Allocate(IEnumerable<DueLine> lines, decimal amount)
    {
        var result = new List<(Guid, decimal)>();
        var left = amount;
        foreach (var line in lines.Where(l => l.Balance > 0).OrderBy(l => l.Month).ThenBy(l => l.SortOrder))
        {
            if (left <= 0) break;
            var take = Math.Min(left, line.Balance);
            result.Add((line.LineId, take));
            left -= take;
        }
        return result;
    }
}
