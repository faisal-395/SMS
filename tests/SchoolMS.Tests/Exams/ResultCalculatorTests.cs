using SchoolMS.Application.Exams;

namespace SchoolMS.Tests.Exams;

public class ResultCalculatorTests
{
    private static readonly ResultRules Strict = new(50, true);

    [Theory]
    [InlineData(100, "A+")]
    [InlineData(90, "A+")]
    [InlineData(89.99, "A")]
    [InlineData(80, "A")]
    [InlineData(79.99, "B")]
    [InlineData(60, "C")]
    [InlineData(50, "D")]
    [InlineData(49.99, "F")]
    [InlineData(0, "F")]
    public void Grade_boundaries_are_inclusive_at_the_minimum(double percent, string grade) =>
        ResultCalculator.Grade((decimal)percent, ResultCalculator.DefaultScale)!.Grade.Should().Be(grade);

    [Theory]
    [InlineData("2", "3", "66.67")]
    [InlineData("1", "3", "33.33")]
    [InlineData("1", "8", "12.5")]
    [InlineData("0.125", "1", "12.5")]
    [InlineData("1", "0", "0")]
    public void Percentages_round_to_two_decimals_half_away_from_zero(string obtained, string total, string expected) =>
        ResultCalculator.Percent(decimal.Parse(obtained, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(total, System.Globalization.CultureInfo.InvariantCulture))
            .Should().Be(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void Percent_rounding_is_away_from_zero_at_the_midpoint() => ResultCalculator.Percent(1, 1600).Should().Be(0.06m);

    [Fact]
    public void Absent_counts_as_zero_and_fails_the_subject()
    {
        var outcome = ResultCalculator.Evaluate([new(100, 33, 95, false), new(100, 33, null, true)], new ResultRules(40, true));
        outcome.Obtained.Should().Be(95);
        outcome.Total.Should().Be(200);
        outcome.Percent.Should().Be(47.5m);
        outcome.FailedSubjects.Should().Be(1);
        outcome.Status.Should().Be(ResultStatus.Fail);
    }

    [Fact]
    public void A_failed_subject_fails_the_result_only_when_the_rule_is_on()
    {
        SubjectScore[] scores = [new(100, 50, 90, false), new(100, 50, 45, false)];
        ResultCalculator.Evaluate(scores, Strict).Status.Should().Be(ResultStatus.Fail);
        ResultCalculator.Evaluate(scores, new ResultRules(50, false)).Status.Should().Be(ResultStatus.Pass);
    }

    [Fact]
    public void Overall_percentage_below_the_pass_mark_fails()
    {
        ResultCalculator.Evaluate([new(100, 30, 45, false), new(100, 30, 50, false)], Strict).Status.Should().Be(ResultStatus.Fail);
        ResultCalculator.Evaluate([new(100, 30, 50, false), new(100, 30, 50, false)], Strict).Status.Should().Be(ResultStatus.Pass);
    }

    [Fact]
    public void Missing_marks_make_the_result_incomplete()
    {
        var o = ResultCalculator.Evaluate([new(100, 50, 80, false), new(100, 50, null, false)], Strict);
        o.Status.Should().Be(ResultStatus.Incomplete);
        o.Percent.Should().BeNull();
        ResultCalculator.Evaluate([], Strict).Status.Should().Be(ResultStatus.Incomplete);
    }

    [Fact]
    public void Ties_share_a_position_and_the_next_position_is_skipped() =>
        ResultCalculator.Positions([90m, 85m, 90m, null, 70m, 85m]).Should().Equal(1, 3, 1, null, 5, 3);

    [Fact]
    public void Weighted_annual_result_uses_term_weightages()
    {
        // 20% × 70 + 30% × 80 + 50% × 90 = 83
        ResultCalculator.Weighted([(70m, 20m), (80m, 30m), (90m, 50m)]).Should().Be(83m);
        // Weights are normalised when they do not add up to 100.
        ResultCalculator.Weighted([(60m, 1m), (90m, 2m)]).Should().Be(80m);
        ResultCalculator.Weighted([(60m, 0m), (90m, 25m)]).Should().Be(90m);
        ResultCalculator.Weighted([(60m, 0m)]).Should().BeNull();
    }

    [Theory]
    [InlineData(1, "1st")]
    [InlineData(2, "2nd")]
    [InlineData(3, "3rd")]
    [InlineData(4, "4th")]
    [InlineData(11, "11th")]
    [InlineData(12, "12th")]
    [InlineData(22, "22nd")]
    [InlineData(101, "101st")]
    public void Ordinals(int n, string text) => ResultCalculator.Ordinal(n).Should().Be(text);
}
