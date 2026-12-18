using SchoolMS.Application.Fees;
using SchoolMS.Domain.Fees;

namespace SchoolMS.Tests.Fees;

public class FeeCalculatorTests
{
    [Theory]
    [InlineData(3000, ConcessionKind.Percentage, 50, 1500)]
    [InlineData(3000, ConcessionKind.Percentage, 15, 450)]
    [InlineData(2750, ConcessionKind.Percentage, 10, 275)]
    [InlineData(2755, ConcessionKind.Percentage, 10, 276)] // 275.5 rounds half away from zero
    [InlineData(3000, ConcessionKind.Fixed, 500, 500)]
    [InlineData(3000, ConcessionKind.Percentage, 150, 3000)] // clamped to 100%
    public void Concession_amount(decimal gross, ConcessionKind kind, decimal value, decimal expected) =>
        FeeCalculator.ConcessionAmount(gross, kind, value).Should().Be(expected);

    [Fact]
    public void Discounts_add_up_but_never_exceed_the_amount()
    {
        FeeCalculator.Discount(3000, [(ConcessionKind.Fixed, 500)], 10).Should().Be(800);
        FeeCalculator.Discount(3000, [(ConcessionKind.Percentage, 100)], 20).Should().Be(3000);
        FeeCalculator.Discount(3000, [], 0).Should().Be(0);
    }

    [Fact]
    public void Sibling_rule_by_rank()
    {
        var s = new FeeSettings { SiblingRuleEnabled = true, SecondChildPercent = 10, ThirdChildPercent = 20 };
        FeeCalculator.SiblingPercent(1, s).Should().Be(0);
        FeeCalculator.SiblingPercent(2, s).Should().Be(10);
        FeeCalculator.SiblingPercent(3, s).Should().Be(20);
        FeeCalculator.SiblingPercent(5, s).Should().Be(20);
        s.SiblingRuleEnabled = false;
        FeeCalculator.SiblingPercent(3, s).Should().Be(0);
    }

    [Fact]
    public void Late_fine_fixed()
    {
        var s = new FeeSettings { LateFineKind = LateFineKind.Fixed, LateFineAmount = 200 };
        var due = new DateOnly(2026, 12, 10);
        FeeCalculator.LateFine(s, due, due).Should().Be(0, "paying on the due date is on time");
        FeeCalculator.LateFine(s, due, due.AddDays(1)).Should().Be(200);
        FeeCalculator.LateFine(s, due, due.AddDays(40)).Should().Be(200);
    }

    [Fact]
    public void Late_fine_per_day_with_cap()
    {
        var s = new FeeSettings { LateFineKind = LateFineKind.PerDay, LateFineAmount = 20, LateFineCap = 300 };
        var due = new DateOnly(2026, 12, 10);
        FeeCalculator.LateFine(s, due, due.AddDays(3)).Should().Be(60);
        FeeCalculator.LateFine(s, due, due.AddDays(15)).Should().Be(300);
        FeeCalculator.LateFine(s, due, due.AddDays(30)).Should().Be(300);
        s.LateFineCap = 0;
        FeeCalculator.LateFine(s, due, due.AddDays(30)).Should().Be(600, "0 means no cap");
        s.LateFineKind = LateFineKind.None;
        FeeCalculator.LateFine(s, due, due.AddDays(30)).Should().Be(0);
    }

    [Fact]
    public void Allocation_pays_oldest_month_first_then_line_order()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), d = Guid.NewGuid();
        var lines = new[]
        {
            new FeeCalculator.DueLine(c, new(2026, 12, 1), 1, 3000),
            new FeeCalculator.DueLine(b, new(2026, 11, 1), 2, 500),
            new FeeCalculator.DueLine(a, new(2026, 11, 1), 1, 3000),
            new FeeCalculator.DueLine(d, new(2026, 10, 1), 1, 0),
        };
        FeeCalculator.Allocate(lines, 4000).Should().Equal((a, 3000m), (b, 500m), (c, 500m));
        FeeCalculator.Allocate(lines, 100).Should().Equal((a, 100m));
    }

    [Fact]
    public void Head_frequency_rules()
    {
        var start = new DateOnly(2026, 4, 1);
        FeeCalculator.AppliesInMonth(FeeFrequency.Monthly, [], new(2026, 7, 1), start).Should().BeTrue();
        FeeCalculator.AppliesInMonth(FeeFrequency.Annual, [], new(2026, 4, 1), start).Should().BeTrue();
        FeeCalculator.AppliesInMonth(FeeFrequency.Annual, [], new(2026, 5, 1), start).Should().BeFalse();
        FeeCalculator.AppliesInMonth(FeeFrequency.Annual, [8], new(2026, 8, 1), start).Should().BeTrue();
        FeeCalculator.AppliesInMonth(FeeFrequency.CustomMonths, [3, 10], new(2026, 10, 1), start).Should().BeTrue();
        FeeCalculator.AppliesInMonth(FeeFrequency.CustomMonths, [3, 10], new(2026, 11, 1), start).Should().BeFalse();

        FeeCalculator.OneTimeApplies(new(2026, 6, 15), new(2026, 6, 1), start, false).Should().BeTrue();
        FeeCalculator.OneTimeApplies(new(2026, 6, 15), new(2026, 5, 1), start, false).Should().BeFalse("not admitted yet");
        FeeCalculator.OneTimeApplies(new(2026, 6, 15), new(2026, 7, 1), start, true).Should().BeFalse("already billed");
        FeeCalculator.OneTimeApplies(new(2024, 4, 1), new(2026, 4, 1), start, false).Should().BeFalse("admitted in an earlier session");
    }

    [Fact]
    public void Due_date_is_clamped_to_the_month()
    {
        FeeCalculator.DueDate(new(2026, 2, 1), 31).Should().Be(new DateOnly(2026, 2, 28));
        FeeCalculator.DueDate(new(2026, 12, 1), 10).Should().Be(new DateOnly(2026, 12, 10));
    }
}
