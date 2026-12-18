namespace SchoolMS.Application.Exams;

public sealed record GradeBand(string Grade, decimal MinPercent, string? Remarks);

public sealed record ResultRules(decimal PassPercent, bool FailIfAnySubjectFails);

/// <summary>A subject's score. <see cref="Obtained"/> is null when not entered yet; absent counts as zero.</summary>
public sealed record SubjectScore(decimal Total, decimal Passing, decimal? Obtained, bool IsAbsent)
{
    public bool IsEntered => IsAbsent || Obtained is not null;
    public decimal Score => IsAbsent ? 0 : Obtained ?? 0;
    public bool Passed => IsEntered && !IsAbsent && Score >= Passing;
}

public enum ResultStatus { Pass, Fail, Incomplete }

public sealed record Outcome(decimal Obtained, decimal Total, decimal? Percent, ResultStatus Status, int FailedSubjects);

/// <summary>Pure result rules (unit-tested): percentages, grades, pass/fail, positions and weighting.</summary>
public static class ResultCalculator
{
    public static readonly GradeBand[] DefaultScale =
    [
        new("A+", 90, "Outstanding"),
        new("A", 80, "Excellent"),
        new("B", 70, "Very good"),
        new("C", 60, "Good"),
        new("D", 50, "Fair"),
        new("F", 0, "Needs improvement"),
    ];

    /// <summary>Percentage to two decimals, half away from zero.</summary>
    public static decimal Percent(decimal obtained, decimal total) =>
        total <= 0 ? 0 : Math.Round(obtained * 100m / total, 2, MidpointRounding.AwayFromZero);

    /// <summary>The band with the highest minimum that the percentage reaches.</summary>
    public static GradeBand? Grade(decimal percent, IReadOnlyList<GradeBand> scale) =>
        scale.Where(b => percent >= b.MinPercent).MaxBy(b => b.MinPercent);

    /// <summary>
    /// Totals and pass/fail. Incomplete while any subject has no marks. Absent counts as zero and
    /// as failing that subject. Fails when the percentage is below the pass mark or (if the rule is
    /// on) any subject is below its passing marks.
    /// </summary>
    public static Outcome Evaluate(IReadOnlyList<SubjectScore> subjects, ResultRules rules)
    {
        if (subjects.Count == 0) return new Outcome(0, 0, null, ResultStatus.Incomplete, 0);
        var obtained = subjects.Sum(s => s.Score);
        var total = subjects.Sum(s => s.Total);
        var failed = subjects.Count(s => s.IsEntered && !s.Passed);
        if (subjects.Any(s => !s.IsEntered)) return new Outcome(obtained, total, null, ResultStatus.Incomplete, failed);
        var percent = Percent(obtained, total);
        var pass = percent >= rules.PassPercent && !(rules.FailIfAnySubjectFails && failed > 0);
        return new Outcome(obtained, total, percent, pass ? ResultStatus.Pass : ResultStatus.Fail, failed);
    }

    /// <summary>Standard competition ranking: equal percentages share a position (1, 1, 3). Nulls get no position.</summary>
    public static IReadOnlyList<int?> Positions(IReadOnlyList<decimal?> percents)
    {
        var result = new int?[percents.Count];
        foreach (var (p, i) in percents.Select((p, i) => (p, i)))
        {
            if (p is not { } value) continue;
            result[i] = 1 + percents.Count(o => o is { } other && other > value);
        }
        return result;
    }

    /// <summary>Weighted average of term percentages. Terms with zero weight are ignored. Null when nothing is weighted.</summary>
    public static decimal? Weighted(IEnumerable<(decimal Percent, decimal Weight)> terms)
    {
        var list = terms.Where(t => t.Weight > 0).ToList();
        var weight = list.Sum(t => t.Weight);
        return weight <= 0 ? null : Math.Round(list.Sum(t => t.Percent * t.Weight) / weight, 2, MidpointRounding.AwayFromZero);
    }

    public static string Ordinal(int n) => (n % 100) switch
    {
        11 or 12 or 13 => $"{n}th",
        _ => (n % 10) switch { 1 => $"{n}st", 2 => $"{n}nd", 3 => $"{n}rd", _ => $"{n}th" },
    };
}
