using SchoolMS.Licensing;

namespace SchoolMS.Application.Security;

/// <summary>
/// Which licence module each permission belongs to. A permission of a module the licence does not include is taken
/// away from every user (see the Web project's LicensedPermissionsTransformation), so its pages, menu items, buttons,
/// downloads and service calls are all unavailable. Permissions not listed here are core.
/// </summary>
public static class ModulePermissions
{
    public static string? ModuleOf(string permission) => permission switch
    {
        _ when permission.StartsWith("Permissions.Attendance.", StringComparison.Ordinal) => LicenseModules.Attendance,
        _ when permission.StartsWith("Permissions.Exams.", StringComparison.Ordinal) => LicenseModules.Exams,
        _ when permission.StartsWith("Permissions.Sms.", StringComparison.Ordinal) => LicenseModules.Sms,
        Permissions.Payroll.Manage or Permissions.Staff.Attendance => LicenseModules.Payroll,
        _ => null,
    };

    public static bool IsLicensed(string permission, IReadOnlySet<string> modules) =>
        ModuleOf(permission) is not { } module || modules.Contains(module);

    /// <summary>The permissions a module controls (for the Licence page and tests).</summary>
    public static IReadOnlyList<string> Of(string module) => Permissions.All.Where(p => ModuleOf(p) == module).ToList();
}
