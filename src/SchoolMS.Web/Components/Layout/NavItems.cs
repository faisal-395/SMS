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
        new("Administration", Icons.Material.Outlined.AdminPanelSettings,
        [
            new("Users", "/admin/users", Icons.Material.Outlined.ManageAccounts, Permissions.Admin.Users),
            new("Audit log", "/admin/audit", Icons.Material.Outlined.History, Permissions.Admin.AuditLog),
        ]),
    ];
}
