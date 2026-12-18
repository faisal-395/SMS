using FluentValidation;
using SchoolMS.Domain.Attendance;

namespace SchoolMS.Application.Attendance;

public sealed record AttendanceSheetRow(
    Guid StudentId, string? RollNo, string AdmissionNo, string Name, string FatherName, bool HasPhoto,
    AttendanceStatus Status, string? Remarks, bool IsSaved);

public sealed record AttendanceSheet(
    Guid SessionId, Guid SectionId, string SectionLabel, DateOnly Date, DayKind DayKind, string? HolidayTitle,
    bool IsFuture, bool IsLocked, int EditDaysBack, bool AlreadyMarked, string? MarkedBy, DateTime? MarkedAt,
    IReadOnlyList<AttendanceSheetRow> Rows)
{
    /// <summary>Saving is blocked for holidays, future dates and locked dates.</summary>
    public bool CanSave => !IsFuture && !IsLocked && DayKind != DayKind.Holiday && Rows.Count > 0;
}

public sealed record AttendanceEntry(Guid StudentId, AttendanceStatus Status, string? Remarks = null);

public sealed record SaveAttendanceRequest(Guid SectionId, DateOnly Date, IReadOnlyList<AttendanceEntry> Entries);

public sealed record AttendanceSaveResult(AttendanceCounts Counts, int SmsQueued);

public sealed class HolidayModel
{
    public Guid? Id { get; set; }
    public string Title { get; set; } = "";
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
}

public sealed class HolidayValidator : AbstractValidator<HolidayModel>
{
    public HolidayValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(100);
        RuleFor(x => x.FromDate).NotNull();
        RuleFor(x => x.ToDate).NotNull()
            .GreaterThanOrEqualTo(x => x.FromDate).When(x => x.FromDate is not null).WithMessage("'To' must be on or after 'From'.");
        RuleFor(x => x).Must(x => x.FromDate is null || x.ToDate is null || x.ToDate.Value.DayNumber - x.FromDate.Value.DayNumber <= 120)
            .WithMessage("A holiday can be at most 120 days long.").WithName("ToDate");
    }
}

public sealed record HolidayRow(Guid Id, string Title, DateOnly FromDate, DateOnly ToDate)
{
    public int Days => ToDate.DayNumber - FromDate.DayNumber + 1;
}

public sealed class AttendanceSettingsModel
{
    public int EditDaysBack { get; set; } = 3;
    public HashSet<DayOfWeek> WeeklyOff { get; set; } = [DayOfWeek.Sunday];
    public bool AbsentSms { get; set; } = true;
}

public sealed class AttendanceSettingsValidator : AbstractValidator<AttendanceSettingsModel>
{
    public AttendanceSettingsValidator()
    {
        RuleFor(x => x.EditDaysBack).InclusiveBetween(0, 60);
        RuleFor(x => x.WeeklyOff).Must(w => w.Count < 7).WithMessage("At least one day a week must be a school day.");
    }
}

// ---- Reports ----

public sealed record RegisterDay(DateOnly Date, DayKind Kind, string? Title, int Present, int Marked);

public sealed record RegisterRow(Guid StudentId, string? RollNo, string AdmissionNo, string Name, IReadOnlyList<AttendanceStatus?> Cells, AttendanceCounts Counts);

public sealed record AttendanceRegister(Guid SectionId, string SectionLabel, string SessionName, DateOnly Month, IReadOnlyList<RegisterDay> Days, IReadOnlyList<RegisterRow> Rows)
{
    public int SchoolDays => Days.Count(d => d.Kind != DayKind.Holiday && d.Marked > 0);
}

public sealed record PercentFilter(DateOnly From, DateOnly To, Guid? ClassId = null, Guid? SectionId = null, decimal? Below = null);

public sealed record PercentRow(Guid StudentId, string AdmissionNo, string Name, string FatherName, string? ClassLabel, string? GuardianMobile, AttendanceCounts Counts);

public sealed record AbsenteeRow(
    Guid StudentId, string AdmissionNo, string Name, string FatherName, string ClassLabel, int ClassOrder,
    AttendanceStatus Status, string? Remarks, string? GuardianMobile, string? SmsStatus);

public sealed record UnmarkedSection(Guid SectionId, string Label, string? ClassTeacher, int Students);

public sealed record DailyAttendance(DateOnly Date, DayKind DayKind, string? HolidayTitle, AttendanceCounts Counts,
    IReadOnlyList<AbsenteeRow> Absentees, IReadOnlyList<UnmarkedSection> Unmarked);

public sealed record StudentMonthAttendance(DateOnly Month, AttendanceCounts Counts);

public sealed record StudentDayAttendance(DateOnly Date, AttendanceStatus? Status, DayKind Kind, string? Title, string? Remarks);

public sealed record StudentAttendanceSummary(
    string SessionName, AttendanceCounts Counts, IReadOnlyList<StudentMonthAttendance> Months, IReadOnlyList<StudentDayAttendance> RecentAbsences);
