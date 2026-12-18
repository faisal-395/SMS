using SchoolMS.Domain.Attendance;

namespace SchoolMS.Application.Attendance;

public sealed record AttendanceCounts(int Present, int Absent, int Late, int Leave)
{
    public static readonly AttendanceCounts Zero = new(0, 0, 0, 0);
    public int Total => Present + Absent + Late + Leave;
    /// <summary>Late counts as attended. Null when nothing was marked.</summary>
    public decimal? Percent => AttendanceRules.Percent(this);

    public AttendanceCounts Add(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Present => this with { Present = Present + 1 },
        AttendanceStatus.Absent => this with { Absent = Absent + 1 },
        AttendanceStatus.Late => this with { Late = Late + 1 },
        _ => this with { Leave = Leave + 1 },
    };

    public static AttendanceCounts From(IEnumerable<AttendanceStatus> statuses) => statuses.Aggregate(Zero, (c, s) => c.Add(s));
}

public enum DayKind { School, WeeklyOff, Holiday }

/// <summary>Pure attendance rules (unit-tested).</summary>
public static class AttendanceRules
{
    /// <summary>
    /// A date is locked once it is more than <paramref name="editDaysBack"/> days old. Locked
    /// attendance can only be changed by users with the EditLocked permission (Admin).
    /// </summary>
    public static bool IsLocked(DateOnly date, DateOnly today, int editDaysBack) => today.DayNumber - date.DayNumber > Math.Max(0, editDaysBack);

    public static DayKind KindOf(DateOnly date, IReadOnlySet<DayOfWeek> weeklyOff, IReadOnlyDictionary<DateOnly, string> holidays) =>
        holidays.ContainsKey(date) ? DayKind.Holiday : weeklyOff.Contains(date.DayOfWeek) ? DayKind.WeeklyOff : DayKind.School;

    /// <summary>
    /// Attendance % = (Present + Late) / days marked, rounded to one decimal. Records on holidays
    /// must be left out by the caller. Leave counts as a marked day that was not attended.
    /// </summary>
    public static decimal? Percent(AttendanceCounts c) =>
        c.Total == 0 ? null : Math.Round((c.Present + c.Late) * 100m / c.Total, 1, MidpointRounding.AwayFromZero);

    /// <summary>Expands holiday ranges into single dates within [from, to].</summary>
    public static Dictionary<DateOnly, string> ExpandHolidays(IEnumerable<(DateOnly From, DateOnly To, string Title)> holidays, DateOnly from, DateOnly to)
    {
        var map = new Dictionary<DateOnly, string>();
        foreach (var h in holidays)
        {
            var start = h.From > from ? h.From : from;
            var end = h.To < to ? h.To : to;
            for (var d = start; d <= end; d = d.AddDays(1)) map.TryAdd(d, h.Title);
        }
        return map;
    }

    public static string Code(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Present => "P",
        AttendanceStatus.Absent => "A",
        AttendanceStatus.Late => "L",
        _ => "Lv",
    };

    /// <summary>The next status when a teacher taps a student: Present → Absent → Late → Leave → Present.</summary>
    public static AttendanceStatus Next(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Present => AttendanceStatus.Absent,
        AttendanceStatus.Absent => AttendanceStatus.Late,
        AttendanceStatus.Late => AttendanceStatus.Leave,
        _ => AttendanceStatus.Present,
    };
}
