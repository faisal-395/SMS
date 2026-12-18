using SchoolMS.Application.Attendance;
using SchoolMS.Application.Fees;

namespace SchoolMS.Application.Dashboard;

public enum DashboardKind { Admin, Accountant, Teacher, Basic }

public sealed record ClassStrength(string ClassName, int Boys, int Girls)
{
    public int Total => Boys + Girls;
}

public sealed record MonthFee(DateOnly Month, decimal Billed, decimal Collected);

public sealed record TodayAttendance(DayKind Kind, string? HolidayTitle, AttendanceCounts Counts, int SectionsMarked, int SectionsTotal);

public sealed record FeeOverview(decimal CollectedToday, int ReceiptsToday, decimal CollectedThisMonth, decimal BilledThisMonth, decimal Outstanding, int Defaulters)
{
    /// <summary>Share of this month's bill collected so far.</summary>
    public decimal? RecoveryPercent => BilledThisMonth > 0 ? Math.Round(100m * Math.Min(CollectedThisMonth, BilledThisMonth) / BilledThisMonth, 1) : null;
}

public sealed record AdminDashboard(
    int Students, IReadOnlyList<ClassStrength> ByClass, TodayAttendance Attendance, FeeOverview Fees, IReadOnlyList<MonthFee> Trend,
    int AdmissionsThisMonth, int WithdrawalsThisMonth, int StaffPresent, int StaffOnRoll, bool StaffMarked, int SmsPending, int SmsFailed);

public sealed record RecentPayment(Guid StudentId, string ReceiptNo, string StudentName, string? ClassLabel, decimal Amount, DateOnly Date, string? ReceivedBy);

public sealed record DayCollection(DateOnly Date, decimal Amount);

public sealed record AccountantDashboard(FeeOverview Fees, IReadOnlyList<DefaulterRow> TopDefaulters, IReadOnlyList<RecentPayment> RecentPayments,
    IReadOnlyList<DayCollection> ThisMonth, IReadOnlyList<MonthFee> Trend);

public sealed record TeacherSection(Guid SectionId, string Label, bool IsClassTeacher, int Students, bool MarkedToday, int AbsentToday, IReadOnlyList<string> Subjects);

public sealed record PendingMarks(Guid TermId, string TermName, Guid SectionId, string SectionLabel, Guid SubjectId, string SubjectName, int Entered, int Students);

public sealed record TeacherDashboard(string? Name, DayKind TodayKind, string? HolidayTitle, IReadOnlyList<TeacherSection> Sections, IReadOnlyList<PendingMarks> Pending);

public enum SearchKind { Student, Staff, Voucher, Receipt }

public sealed record SearchHit(SearchKind Kind, string Title, string? Subtitle, string Url);
