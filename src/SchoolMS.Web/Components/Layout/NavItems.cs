using MudBlazor;
using SchoolMS.Application.Security;

namespace SchoolMS.Web.Components.Layout;

public sealed record NavLinkItem(string Title, string Href, string Icon, string? Permission = null, bool Exact = false);

public sealed record NavGroupItem(string Title, string Icon, IReadOnlyList<NavLinkItem> Links);

/// <summary>Side menu, grouped by module. Items are hidden when the user lacks the permission.</summary>
public static class NavItems
{
    public static readonly NavLinkItem Dashboard = new("Dashboard", "/", Icons.Material.Outlined.Dashboard, Exact: true);
    public static readonly NavLinkItem Reports = new("Reports", "/reports", Icons.Material.Outlined.Assessment, Exact: true);

    public static IReadOnlyList<NavGroupItem> Groups { get; } =
    [
        new("School setup", Icons.Material.Outlined.Apartment,
        [
            new("Profile", "/school/profile", Icons.Material.Outlined.Info, Permissions.School.View),
            new("Sessions", "/school/sessions", Icons.Material.Outlined.DateRange, Permissions.School.View),
            new("Classes & sections", "/school/classes", Icons.Material.Outlined.Class, Permissions.School.View),
            new("Subjects", "/school/subjects", Icons.Material.Outlined.MenuBook, Permissions.School.View),
            new("Teacher assignments", "/school/teacher-assignments", Icons.Material.Outlined.AssignmentInd, Permissions.School.View),
        ]),
        new("Students", Icons.Material.Outlined.School,
        [
            new("All students", "/students", Icons.Material.Outlined.Groups, Permissions.Students.View, Exact: true),
            new("New admission", "/students/admit", Icons.Material.Outlined.PersonAdd, Permissions.Students.Admit),
            new("Import from Excel", "/students/import", Icons.Material.Outlined.UploadFile, Permissions.Students.Import),
            new("Promotion", "/students/promotion", Icons.Material.Outlined.Upgrade, Permissions.Students.Promote),
        ]),
        new("Attendance", Icons.Material.Outlined.EventAvailable,
        [
            new("Mark attendance", "/attendance", Icons.Material.Outlined.HowToReg, Permissions.Attendance.Mark, Exact: true),
            new("Daily absentees", "/attendance/daily", Icons.Material.Outlined.Today, Permissions.Attendance.Reports),
            new("Monthly register", "/attendance/register", Icons.Material.Outlined.CalendarViewMonth, Permissions.Attendance.Reports),
            new("Attendance %", "/attendance/percent", Icons.Material.Outlined.Percent, Permissions.Attendance.Reports),
            new("Holidays & settings", "/attendance/holidays", Icons.Material.Outlined.BeachAccess, Permissions.Attendance.Mark),
        ]),
        new("Exams", Icons.Material.Outlined.Quiz,
        [
            new("Enter marks", "/exams/marks", Icons.Material.Outlined.EditNote, Permissions.Exams.EnterMarks),
            new("Results", "/exams/results", Icons.Material.Outlined.Leaderboard, Permissions.Exams.Results),
            new("Result remarks", "/exams/remarks", Icons.Material.Outlined.RateReview, Permissions.Exams.EnterMarks),
            new("Exam terms", "/exams", Icons.Material.Outlined.Quiz, Permissions.Exams.Setup, Exact: true),
            new("Papers", "/exams/papers", Icons.Material.Outlined.Description, Permissions.Exams.Setup),
            new("Grades & pass rules", "/exams/settings", Icons.Material.Outlined.Tune, Permissions.Exams.Setup),
        ]),
        new("Fees", Icons.Material.Outlined.Payments,
        [
            new("Collect fee", "/fees/collect", Icons.Material.Outlined.PointOfSale, Permissions.Fees.Collect),
            new("Vouchers", "/fees/vouchers", Icons.Material.Outlined.ReceiptLong, Permissions.Fees.View),
            new("Defaulters", "/fees/reports/defaulters", Icons.Material.Outlined.WarningAmber, Permissions.Fees.Reports),
            new("Collection report", "/fees/reports/collection", Icons.Material.Outlined.Summarize, Permissions.Fees.Reports),
            new("Monthly summary", "/fees/reports/summary", Icons.Material.Outlined.Insights, Permissions.Fees.Reports),
            new("Concessions", "/fees/concessions", Icons.Material.Outlined.Discount, Permissions.Fees.View),
            new("Fee structure", "/fees/structure", Icons.Material.Outlined.TableChart, Permissions.Fees.View),
            new("Fee heads", "/fees/heads", Icons.Material.Outlined.Category, Permissions.Fees.View),
            new("Fee settings", "/fees/settings", Icons.Material.Outlined.Tune, Permissions.Fees.Setup),
        ]),
        new("SMS", Icons.Material.Outlined.Sms,
        [
            new("Send SMS", "/sms/compose", Icons.Material.Outlined.Send, Permissions.Sms.Send),
            new("Outbox", "/sms", Icons.Material.Outlined.Outbox, Permissions.Sms.Send, Exact: true),
            new("Templates", "/sms/templates", Icons.Material.Outlined.TextSnippet, Permissions.Sms.Send),
            new("SMS settings", "/sms/settings", Icons.Material.Outlined.SettingsInputAntenna, Permissions.Sms.Manage),
        ]),
        new("Staff & payroll", Icons.Material.Outlined.Badge,
        [
            new("Staff", "/staff", Icons.Material.Outlined.Badge, Permissions.Staff.View, Exact: true),
            new("Staff attendance", "/staff/attendance", Icons.Material.Outlined.HowToReg, Permissions.Staff.Attendance, Exact: true),
            new("Staff register", "/staff/attendance/register", Icons.Material.Outlined.CalendarViewMonth, Permissions.Staff.View),
            new("Monthly salaries", "/payroll", Icons.Material.Outlined.Payments, Permissions.Payroll.Manage, Exact: true),
            new("Allowances & rules", "/payroll/setup", Icons.Material.Outlined.Tune, Permissions.Payroll.Manage),
        ]),
        new("Administration", Icons.Material.Outlined.AdminPanelSettings,
        [
            new("Users", "/admin/users", Icons.Material.Outlined.ManageAccounts, Permissions.Admin.Users),
            new("Audit log", "/admin/audit", Icons.Material.Outlined.History, Permissions.Admin.AuditLog),
            new("Backups", "/admin/backups", Icons.Material.Outlined.Backup, Permissions.Admin.Backup),
            new("Licence", "/admin/license", Icons.Material.Outlined.VerifiedUser, Permissions.Admin.License),
        ]),
    ];
}
