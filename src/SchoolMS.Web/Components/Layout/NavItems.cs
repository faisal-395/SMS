using MudBlazor;
using SchoolMS.Application.Security;

namespace SchoolMS.Web.Components.Layout;

public sealed record NavLinkItem(string Title, string Href, string Icon, string? Permission = null, bool Exact = false);

public sealed record NavGroupItem(string Title, string Icon, IReadOnlyList<NavLinkItem> Links);

/// <summary>Side menu, grouped by module. Items are hidden when the user lacks the permission.</summary>
public static class NavItems
{
    public static readonly NavLinkItem Dashboard = new("Dashboard", "/", Icons.Material.Outlined.Dashboard, Exact: true);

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
        new("Staff & payroll", Icons.Material.Outlined.Badge,
        [
            new("Staff", "/staff", Icons.Material.Outlined.Badge, Permissions.Staff.View, Exact: true),
        ]),
        new("Administration", Icons.Material.Outlined.AdminPanelSettings,
        [
            new("Users", "/admin/users", Icons.Material.Outlined.ManageAccounts, Permissions.Admin.Users),
            new("Audit log", "/admin/audit", Icons.Material.Outlined.History, Permissions.Admin.AuditLog),
        ]),
    ];
}
