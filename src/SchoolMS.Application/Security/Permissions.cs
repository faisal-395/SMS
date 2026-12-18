using System.Reflection;

namespace SchoolMS.Application.Security;

/// <summary>
/// Every permission is an authorization policy name. Use e.g.
/// <c>[Authorize(Policy = Permissions.Fees.Collect)]</c> instead of checking role names.
/// </summary>
public static class Permissions
{
    public const string ClaimType = "permission";
    public const string Prefix = "Permissions.";

    public static class School
    {
        public const string View = "Permissions.School.View";
        public const string Manage = "Permissions.School.Manage";
    }

    public static class Students
    {
        public const string View = "Permissions.Students.View";
        public const string Admit = "Permissions.Students.Admit";
        public const string Edit = "Permissions.Students.Edit";
        public const string Import = "Permissions.Students.Import";
        public const string Promote = "Permissions.Students.Promote";
        public const string Withdraw = "Permissions.Students.Withdraw";
    }

    public static class Fees
    {
        public const string View = "Permissions.Fees.View";
        public const string Setup = "Permissions.Fees.Setup";
        public const string Generate = "Permissions.Fees.Generate";
        public const string Collect = "Permissions.Fees.Collect";
        public const string Reverse = "Permissions.Fees.Reverse";
        public const string Reports = "Permissions.Fees.Reports";
    }

    public static class Attendance
    {
        public const string Mark = "Permissions.Attendance.Mark";
        /// <summary>Edit attendance older than the allowed number of days.</summary>
        public const string EditLocked = "Permissions.Attendance.EditLocked";
        public const string Reports = "Permissions.Attendance.Reports";
        public const string Holidays = "Permissions.Attendance.Holidays";
    }

    public static class Sms
    {
        public const string Send = "Permissions.Sms.Send";
        public const string Manage = "Permissions.Sms.Manage";
    }

    public static class Exams
    {
        public const string Setup = "Permissions.Exams.Setup";
        public const string EnterMarks = "Permissions.Exams.EnterMarks";
        public const string Publish = "Permissions.Exams.Publish";
        public const string Results = "Permissions.Exams.Results";
    }

    public static class Staff
    {
        public const string View = "Permissions.Staff.View";
        public const string Manage = "Permissions.Staff.Manage";
        public const string Attendance = "Permissions.Staff.Attendance";
    }

    public static class Payroll
    {
        public const string Manage = "Permissions.Payroll.Manage";
    }

    public static class Reports
    {
        public const string View = "Permissions.Reports.View";
    }

    public static class Admin
    {
        public const string Users = "Permissions.Admin.Users";
        public const string Backup = "Permissions.Admin.Backup";
        public const string License = "Permissions.Admin.License";
        public const string AuditLog = "Permissions.Admin.AuditLog";
    }

    /// <summary>All permission names, discovered by reflection.</summary>
    public static IReadOnlyList<string> All { get; } = typeof(Permissions)
        .GetNestedTypes(BindingFlags.Public | BindingFlags.Static)
        .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static))
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (string)f.GetRawConstantValue()!)
        .ToList();

    public static bool IsPermission(string? name) => name is not null && name.StartsWith(Prefix, StringComparison.Ordinal);
}

/// <summary>Default permissions per role, applied when roles are created or synced at startup.</summary>
public static class RolePermissions
{
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Defaults { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Roles.Admin] = Permissions.All,
        [Roles.Vendor] = Permissions.All,
        [Roles.Principal] = Permissions.All.Where(p => p is not Permissions.Admin.Users and not Permissions.Admin.License).ToList(),
        [Roles.Accountant] =
        [
            Permissions.School.View,
            Permissions.Students.View, Permissions.Students.Admit, Permissions.Students.Edit, Permissions.Students.Withdraw,
            Permissions.Fees.View, Permissions.Fees.Setup, Permissions.Fees.Generate, Permissions.Fees.Collect, Permissions.Fees.Reports,
            Permissions.Sms.Send,
            Permissions.Staff.View, Permissions.Staff.Attendance, Permissions.Payroll.Manage,
            Permissions.Reports.View,
        ],
        [Roles.Teacher] =
        [
            Permissions.Students.View,
            Permissions.Attendance.Mark,
            Permissions.Attendance.Reports,
            Permissions.Exams.EnterMarks,
            Permissions.Exams.Results,
        ],
    };
}
