namespace SchoolMS.Application.Security;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Principal = "Principal";
    public const string Accountant = "Accountant";
    public const string Teacher = "Teacher";
    /// <summary>Hidden support role. Never offered in the UI.</summary>
    public const string Vendor = "Vendor";

    public static readonly string[] All = [Admin, Principal, Accountant, Teacher, Vendor];
    /// <summary>Roles that can be assigned from the Users page.</summary>
    public static readonly string[] Assignable = [Admin, Principal, Accountant, Teacher];
}
