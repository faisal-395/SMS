using MudBlazor;
using SchoolMS.Application.Security;

namespace SchoolMS.Web.Components.Pages.Reports;

[Flags]
public enum ReportExports { None = 0, Pdf = 1, Excel = 2, Print = 4 }

public sealed record ReportItem(string Group, string Title, string Description, string Href, string Icon, string Permission, ReportExports Exports);

/// <summary>Every report in the app, in one place. Shown on the reports hub, filtered by the user's permissions.</summary>
public static class ReportCatalog
{
    public static IReadOnlyList<ReportItem> All { get; } =
    [
        new("Students", "Student list", "Students by class, section and status; ID cards for a section.", "/students", Icons.Material.Outlined.Groups, Permissions.Students.View, ReportExports.Excel | ReportExports.Pdf),
        new("Attendance", "Daily attendance", "Absentees, late and leave for a day, and sections not yet marked.", "/attendance/daily", Icons.Material.Outlined.Today, Permissions.Attendance.Reports, ReportExports.Excel | ReportExports.Print),
        new("Attendance", "Monthly register", "A section's register for a month, day by day.", "/attendance/register", Icons.Material.Outlined.CalendarViewMonth, Permissions.Attendance.Reports, ReportExports.Pdf | ReportExports.Excel),
        new("Attendance", "Attendance %", "Each student's attendance percentage over a period; find students below a threshold.", "/attendance/percent", Icons.Material.Outlined.Percent, Permissions.Attendance.Reports, ReportExports.Excel | ReportExports.Print),
        new("Fees", "Defaulters", "Students with overdue fees, months overdue and outstanding amount.", "/fees/reports/defaulters", Icons.Material.Outlined.WarningAmber, Permissions.Fees.Reports, ReportExports.Excel | ReportExports.Print),
        new("Fees", "Collection report", "Payments received in a date range, by collector and method.", "/fees/reports/collection", Icons.Material.Outlined.Summarize, Permissions.Fees.Reports, ReportExports.Excel | ReportExports.Print),
        new("Fees", "Monthly fee summary", "Billed vs collected vs outstanding for a month, by class.", "/fees/reports/summary", Icons.Material.Outlined.Insights, Permissions.Fees.Reports, ReportExports.Excel | ReportExports.Print),
        new("Fees", "Fee vouchers", "Vouchers by month, class or status; print in bulk (3 copies).", "/fees/vouchers", Icons.Material.Outlined.ReceiptLong, Permissions.Fees.View, ReportExports.Pdf),
        new("Exams", "Results & gazette", "Class results with positions; result cards and the award list (gazette).", "/exams/results", Icons.Material.Outlined.Leaderboard, Permissions.Exams.Results, ReportExports.Pdf | ReportExports.Excel | ReportExports.Print),
        new("Staff & payroll", "Staff attendance register", "All staff for a month, day by day.", "/staff/attendance/register", Icons.Material.Outlined.CalendarViewMonth, Permissions.Staff.View, ReportExports.Excel | ReportExports.Print),
        new("Staff & payroll", "Salary sheet & slips", "Monthly salary sheet and individual salary slips.", "/payroll", Icons.Material.Outlined.Payments, Permissions.Payroll.Manage, ReportExports.Pdf | ReportExports.Excel),
        new("Administration", "Audit log", "Who changed fees, payments, marks and student records, and when.", "/admin/audit", Icons.Material.Outlined.History, Permissions.Admin.AuditLog, ReportExports.None),
    ];
}
