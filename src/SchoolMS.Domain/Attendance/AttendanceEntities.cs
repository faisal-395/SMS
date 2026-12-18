using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Common;
using SchoolMS.Domain.Students;

namespace SchoolMS.Domain.Attendance;

public enum AttendanceStatus { Present, Absent, Late, Leave }

/// <summary>One record per student per date.</summary>
public class StudentAttendance : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid SessionId { get; set; }
    public AcademicSession? Session { get; set; }
    /// <summary>The section the student was in on that date.</summary>
    public Guid SectionId { get; set; }
    public Section? Section { get; set; }
    public DateOnly Date { get; set; }
    public AttendanceStatus Status { get; set; }
    public string? Remarks { get; set; }
}

/// <summary>A school holiday (one day or a range). Holidays are excluded from attendance %.</summary>
public class Holiday : BaseEntity
{
    public string Title { get; set; } = "";
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
}

public class AttendanceSettings : BaseEntity
{
    /// <summary>Teachers can change attendance up to this many days back; older records need Admin.</summary>
    public int EditDaysBack { get; set; } = 3;
    /// <summary>Weekly days off as a CSV of <see cref="DayOfWeek"/> numbers, e.g. "0" for Sunday.</summary>
    public string WeeklyOffDays { get; set; } = "0";
    /// <summary>Queue an SMS to the guardian when a student is marked absent today.</summary>
    public bool AbsentSms { get; set; } = true;

    public IReadOnlySet<DayOfWeek> WeeklyOff =>
        WeeklyOffDays.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var d) && d is >= 0 and <= 6 ? (DayOfWeek?)d : null)
            .OfType<DayOfWeek>().ToHashSet();
}
