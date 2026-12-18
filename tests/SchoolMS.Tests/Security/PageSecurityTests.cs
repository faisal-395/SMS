using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using SchoolMS.Application.Security;

namespace SchoolMS.Tests.Security;

/// <summary>
/// Security pass: every routable page carries an authorization attribute, only the login/setup
/// pages are anonymous, and each role can only reach the pages its permissions allow.
/// </summary>
public class PageSecurityTests
{
    private static readonly Assembly WebAssembly = typeof(SchoolMS.Web.Infrastructure.UiHelper).Assembly;

    private sealed record Page(Type Type, string Route, bool Anonymous, IReadOnlyList<string?> Policies);

    private static IReadOnlyList<Page> Pages() => WebAssembly.GetTypes()
        .Where(t => typeof(IComponent).IsAssignableFrom(t) && t.GetCustomAttributes<RouteAttribute>().Any())
        .Select(t => new Page(
            t,
            t.GetCustomAttributes<RouteAttribute>().First().Template,
            t.GetCustomAttributes<AllowAnonymousAttribute>(true).Any(),
            t.GetCustomAttributes<AuthorizeAttribute>(true).Select(a => a.Policy).ToList()))
        .OrderBy(p => p.Route)
        .ToList();

    /// <summary>Pages a role can open: every [Authorize] policy on it must be one of the role's permissions.</summary>
    private static IReadOnlyList<string> Reachable(string role)
    {
        var granted = RolePermissions.Defaults[role].ToHashSet();
        return Pages()
            .Where(p => p.Anonymous || p.Policies.All(policy => policy is null || granted.Contains(policy)))
            .Select(p => p.Route)
            .ToList();
    }

    [Fact]
    public void Finds_the_pages()
    {
        Pages().Should().HaveCountGreaterThan(40);
    }

    [Fact]
    public void Every_page_declares_authorization()
    {
        Pages().Where(p => !p.Anonymous && p.Policies.Count == 0)
            .Select(p => p.Route)
            .Should().BeEmpty("every page must have [Authorize] (directly or via _Imports.razor) or an explicit [AllowAnonymous]");
    }

    [Fact]
    public void Only_login_setup_and_error_pages_are_anonymous()
    {
        Pages().Where(p => p.Anonymous).Select(p => p.Route).Should().BeEquivalentTo(
            "/account/login", "/account/access-denied", "/setup", "/activation", "/Error");
    }

    [Fact]
    public void Every_policy_is_a_known_permission()
    {
        var known = Permissions.All.ToHashSet();
        Pages().SelectMany(p => p.Policies).Where(p => p is not null)
            .Should().OnlyContain(p => known.Contains(p!));
    }

    [Fact]
    public void Teachers_cannot_reach_fee_payroll_staff_sms_school_or_admin_pages()
    {
        var reachable = Reachable(Roles.Teacher);
        string[] forbidden = ["/fees", "/payroll", "/staff", "/sms", "/admin", "/school", "/students/admit", "/students/import", "/students/promotion", "/exams/papers", "/exams/settings"];
        reachable.Should().NotContain(r => forbidden.Any(f => r.StartsWith(f, StringComparison.OrdinalIgnoreCase)));
        reachable.Should().Contain(["/", "/attendance", "/exams/marks"]);
        // Holidays are read-only for teachers: the page and AttendanceSetupService demand Attendance.Holidays to edit.
        RolePermissions.Defaults[Roles.Teacher].Should().NotContain(Permissions.Attendance.Holidays);
    }

    [Fact]
    public void Accountants_cannot_reach_admin_or_exam_pages()
    {
        var reachable = Reachable(Roles.Accountant);
        reachable.Should().NotContain(r => r.StartsWith("/admin") || r.StartsWith("/exams") || r.StartsWith("/attendance"));
        reachable.Should().Contain(["/fees/collect", "/payroll"]);
    }

    [Fact]
    public void Principals_cannot_manage_users_or_the_licence()
    {
        var reachable = Reachable(Roles.Principal);
        reachable.Should().NotContain(["/admin/users", "/admin/license"]);
        reachable.Should().Contain("/admin/backups");
    }

    [Fact]
    public void Admins_can_reach_every_page()
    {
        Reachable(Roles.Admin).Should().HaveCount(Pages().Count);
    }
}
