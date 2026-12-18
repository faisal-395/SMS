namespace SchoolMS.Application.Abstractions;

public interface IClock
{
    DateTime UtcNow { get; }
    /// <summary>Today's date in Asia/Karachi.</summary>
    DateOnly Today { get; }
    DateTime ToLocal(DateTime utc);
}

public sealed class SystemClock : IClock
{
    public static readonly TimeZoneInfo Pakistan = FindPakistanZone();

    public DateTime UtcNow => DateTime.UtcNow;
    public DateOnly Today => DateOnly.FromDateTime(ToLocal(DateTime.UtcNow));
    public DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Pakistan);

    private static TimeZoneInfo FindPakistanZone()
    {
        foreach (var id in new[] { "Asia/Karachi", "Pakistan Standard Time" })
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var tz)) return tz;
        }
        return TimeZoneInfo.CreateCustomTimeZone("PKT", TimeSpan.FromHours(5), "PKT", "PKT");
    }
}
