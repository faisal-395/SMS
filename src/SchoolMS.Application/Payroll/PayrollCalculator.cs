using SchoolMS.Application.Attendance;
using SchoolMS.Domain.Payroll;

namespace SchoolMS.Application.Payroll;

public sealed record ComponentDef(string Name, SalaryComponentKind Kind, SalaryCalcType CalcType, decimal Amount);

public sealed record AbsenceRule(bool Deduct, int FreeAbsences, int LatesPerAbsence, bool DeductLeave)
{
    public static readonly AbsenceRule Default = new(true, 1, 3, false);
}

public sealed record PayLine(string Name, SalaryComponentKind Kind, decimal Amount, bool IsManual = false, bool IsAbsenceDeduction = false);

public sealed record PayResult(decimal PayableBasic, decimal UnpaidDays, IReadOnlyList<PayLine> Lines)
{
    public decimal Allowances => Lines.Where(l => l.Kind == SalaryComponentKind.Allowance).Sum(l => l.Amount);
    public decimal Deductions => Lines.Where(l => l.Kind == SalaryComponentKind.Deduction).Sum(l => l.Amount);
    public decimal Net => PayableBasic + Allowances - Deductions;
}

/// <summary>Pure salary rules. All amounts are rounded to whole rupees.</summary>
public static class PayrollCalculator
{
    public const string AbsenceLineName = "Absence deduction";

    private static decimal Rupees(decimal v) => Math.Round(v, 0, MidpointRounding.AwayFromZero);

    public static DateOnly MonthStart(DateOnly d) => new(d.Year, d.Month, 1);

    public static int DaysIn(DateOnly month) => DateTime.DaysInMonth(month.Year, month.Month);

    /// <summary>Basic for the month, pro-rated by calendar days when the person joined during the month.</summary>
    public static decimal PayableBasic(decimal basic, DateOnly month, DateOnly joinDate)
    {
        var start = MonthStart(month);
        var days = DaysIn(start);
        var end = start.AddDays(days - 1);
        if (joinDate > end) return 0;
        if (joinDate <= start) return basic;
        return Rupees(basic * (end.DayNumber - joinDate.DayNumber + 1) / days);
    }

    public static decimal ComponentAmount(ComponentDef c, decimal basic) =>
        c.CalcType == SalaryCalcType.Fixed ? Rupees(c.Amount) : Rupees(basic * c.Amount / 100);

    /// <summary>Days to deduct: absences, plus every N lates, plus leave if configured, minus the free allowance.</summary>
    public static decimal UnpaidDays(AttendanceCounts c, AbsenceRule rule)
    {
        if (!rule.Deduct) return 0;
        var units = c.Absent + (rule.LatesPerAbsence > 0 ? c.Late / rule.LatesPerAbsence : 0) + (rule.DeductLeave ? c.Leave : 0);
        return Math.Max(0, units - Math.Max(0, rule.FreeAbsences));
    }

    /// <summary>One day's pay is basic ÷ days in the month; the deduction never exceeds the payable basic.</summary>
    public static decimal AbsenceDeduction(decimal basic, decimal payableBasic, int daysInMonth, decimal unpaidDays) =>
        unpaidDays <= 0 || daysInMonth <= 0 ? 0 : Math.Min(payableBasic, Rupees(basic / daysInMonth * unpaidDays));

    /// <summary>
    /// Builds a month's salary. Manual lines are kept; an automatic line with the same name as a manual
    /// line is skipped, so a manual line overrides a component (or the absence deduction).
    /// </summary>
    public static PayResult Calculate(decimal basic, DateOnly month, DateOnly joinDate, IEnumerable<ComponentDef> components,
        AttendanceCounts attendance, AbsenceRule rule, IReadOnlyList<PayLine>? manual = null)
    {
        manual ??= [];
        var payable = PayableBasic(basic, month, joinDate);
        var overridden = manual.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var lines = new List<PayLine>();
        foreach (var c in components.Where(c => !overridden.Contains(c.Name)))
        {
            var amount = ComponentAmount(c, payable);
            if (amount > 0) lines.Add(new PayLine(c.Name, c.Kind, amount));
        }
        var unpaid = UnpaidDays(attendance, rule);
        if (!overridden.Contains(AbsenceLineName))
        {
            var cut = AbsenceDeduction(basic, payable, DaysIn(MonthStart(month)), unpaid);
            if (cut > 0) lines.Add(new PayLine(AbsenceLineName, SalaryComponentKind.Deduction, cut, IsAbsenceDeduction: true));
        }
        lines.AddRange(manual.Select(m => m with { IsManual = true }));
        return new PayResult(payable, unpaid, lines);
    }
}
