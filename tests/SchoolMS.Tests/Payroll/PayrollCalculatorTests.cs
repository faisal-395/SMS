using SchoolMS.Application.Attendance;
using SchoolMS.Application.Common;
using SchoolMS.Application.Payroll;
using SchoolMS.Domain.Payroll;

namespace SchoolMS.Tests.Payroll;

public class PayrollCalculatorTests
{
    private static readonly DateOnly Dec = new(2026, 12, 1);

    [Fact]
    public void Basic_is_pro_rated_by_calendar_days_for_a_mid_month_joiner()
    {
        PayrollCalculator.PayableBasic(31_000, Dec, new(2025, 1, 1)).Should().Be(31_000);
        PayrollCalculator.PayableBasic(31_000, Dec, Dec).Should().Be(31_000);
        PayrollCalculator.PayableBasic(31_000, Dec, new(2026, 12, 22)).Should().Be(10_000, "10 of 31 days");
        PayrollCalculator.PayableBasic(31_000, Dec, new(2027, 1, 1)).Should().Be(0);
        PayrollCalculator.PayableBasic(30_000, new(2027, 2, 1), new(2027, 2, 15)).Should().Be(15_000, "14 of 28 days");
    }

    [Fact]
    public void Components_are_fixed_or_a_rounded_percentage_of_basic()
    {
        PayrollCalculator.ComponentAmount(new("Conveyance", SalaryComponentKind.Allowance, SalaryCalcType.Fixed, 2500), 40_000).Should().Be(2500);
        PayrollCalculator.ComponentAmount(new("House rent", SalaryComponentKind.Allowance, SalaryCalcType.PercentOfBasic, 45), 33_333).Should().Be(15_000);
        PayrollCalculator.ComponentAmount(new("PF", SalaryComponentKind.Deduction, SalaryCalcType.PercentOfBasic, 5), 25_010).Should().Be(1251, "1250.5 rounds away from zero");
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(1, 0, 0, 0)]    // one free absence
    [InlineData(3, 0, 0, 2)]
    [InlineData(1, 3, 0, 1)]    // three lates = one absence
    [InlineData(0, 5, 0, 0)]    // 5 lates = 1 unit, which is free
    [InlineData(2, 6, 4, 3)]    // leave is paid by default
    public void Unpaid_days_follow_the_default_rule(int absent, int late, int leave, int expected) =>
        PayrollCalculator.UnpaidDays(new AttendanceCounts(20, absent, late, leave), AbsenceRule.Default).Should().Be(expected);

    [Fact]
    public void Unpaid_days_respect_the_configured_rule()
    {
        var c = new AttendanceCounts(18, 2, 4, 2);
        PayrollCalculator.UnpaidDays(c, AbsenceRule.Default with { Deduct = false }).Should().Be(0);
        PayrollCalculator.UnpaidDays(c, new AbsenceRule(true, 0, 0, false)).Should().Be(2, "lates never count");
        PayrollCalculator.UnpaidDays(c, new AbsenceRule(true, 0, 2, true)).Should().Be(6);
    }

    [Fact]
    public void Absence_deduction_is_a_days_pay_and_never_exceeds_payable_basic()
    {
        PayrollCalculator.AbsenceDeduction(31_000, 31_000, 31, 2).Should().Be(2000);
        PayrollCalculator.AbsenceDeduction(30_000, 30_000, 31, 1).Should().Be(968);
        PayrollCalculator.AbsenceDeduction(31_000, 5_000, 31, 10).Should().Be(5_000);
        PayrollCalculator.AbsenceDeduction(31_000, 31_000, 31, 0).Should().Be(0);
    }

    [Fact]
    public void Calculate_builds_lines_and_net()
    {
        ComponentDef[] defs =
        [
            new("House rent", SalaryComponentKind.Allowance, SalaryCalcType.PercentOfBasic, 40),
            new("Conveyance", SalaryComponentKind.Allowance, SalaryCalcType.Fixed, 3000),
            new("EOBI", SalaryComponentKind.Deduction, SalaryCalcType.Fixed, 370),
        ];
        var r = PayrollCalculator.Calculate(31_000, Dec, new(2020, 1, 1), defs, new AttendanceCounts(20, 3, 0, 0), AbsenceRule.Default);
        r.Lines.Select(l => (l.Name, l.Amount)).Should().Equal(("House rent", 12_400m), ("Conveyance", 3000m), ("EOBI", 370m), (PayrollCalculator.AbsenceLineName, 2000m));
        (r.Allowances, r.Deductions, r.Net).Should().Be((15_400m, 2370m, 44_030m));
        r.UnpaidDays.Should().Be(2);
    }

    [Fact]
    public void Manual_lines_override_automatic_lines_with_the_same_name()
    {
        ComponentDef[] defs = [new("Conveyance", SalaryComponentKind.Allowance, SalaryCalcType.Fixed, 3000)];
        PayLine[] manual =
        [
            new("conveyance", SalaryComponentKind.Allowance, 0),
            new(PayrollCalculator.AbsenceLineName, SalaryComponentKind.Deduction, 500),
            new("Eid bonus", SalaryComponentKind.Allowance, 5000),
        ];
        var r = PayrollCalculator.Calculate(31_000, Dec, new(2020, 1, 1), defs, new AttendanceCounts(20, 5, 0, 0), AbsenceRule.Default, manual);
        r.Lines.Should().OnlyContain(l => l.IsManual);
        r.Net.Should().Be(31_000 + 5000 - 500);
    }

    [Fact]
    public void Percent_components_use_the_pro_rated_basic()
    {
        ComponentDef[] defs = [new("House rent", SalaryComponentKind.Allowance, SalaryCalcType.PercentOfBasic, 50)];
        var r = PayrollCalculator.Calculate(31_000, Dec, new(2026, 12, 22), defs, AttendanceCounts.Zero, AbsenceRule.Default);
        (r.PayableBasic, r.Allowances).Should().Be((10_000m, 5_000m));
    }

    [Theory]
    [InlineData(0, "Rupees Zero Only")]
    [InlineData(5, "Rupees Five Only")]
    [InlineData(45, "Rupees Forty-Five Only")]
    [InlineData(100, "Rupees One Hundred Only")]
    [InlineData(44_030, "Rupees Forty-Four Thousand Thirty Only")]
    [InlineData(125_500, "Rupees One Lakh Twenty-Five Thousand Five Hundred Only")]
    [InlineData(10_000_000, "Rupees One Crore Only")]
    [InlineData(2_312_345_678, "Rupees Two Hundred Thirty-One Crore Twenty-Three Lakh Forty-Five Thousand Six Hundred Seventy-Eight Only")]
    public void Amount_in_words_uses_lakh_and_crore(long amount, string words) => Money.InWords(amount).Should().Be(words);
}
