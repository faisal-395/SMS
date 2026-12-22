namespace SchoolMS.Licensing;

/// <summary>
/// Sellable modules, ticked per school in the licence generator and signed into the licence's <c>features</c>.
/// Students, admissions, classes, fees (vouchers, collection, receipts, fee reports), staff list, users and backups
/// are the core and always on.
/// </summary>
public static class LicenseModules
{
    /// <summary>Student attendance: marking, daily absentees, monthly register, attendance %, holidays.</summary>
    public const string Attendance = "attendance";
    /// <summary>Exams: terms, papers, marks entry, results, positions, result cards.</summary>
    public const string Exams = "exams";
    /// <summary>SMS to parents: absentee, fee reminders, bulk messages, templates.</summary>
    public const string Sms = "sms";
    /// <summary>Staff attendance and monthly salaries (the staff list itself is core).</summary>
    public const string Payroll = "payroll";

    public static readonly IReadOnlyList<string> All = [Attendance, Exams, Sms, Payroll];

    public static string DisplayName(string module) => module switch
    {
        Attendance => "Student attendance",
        Exams => "Exams & result cards",
        Sms => "SMS to parents",
        Payroll => "Staff attendance & salaries",
        _ => module,
    };

    public static string Description(string module) => module switch
    {
        Attendance => "Mark attendance, absentee lists, monthly register, attendance %",
        Exams => "Exam terms, marks entry, results, positions, result cards",
        Sms => "Absentee and fee-reminder SMS, bulk messages, templates",
        Payroll => "Staff attendance, salary sheet, salary slips",
        _ => "",
    };

    /// <summary>The modules a licence grants. Unknown names (from a newer generator) are ignored.</summary>
    public static IReadOnlySet<string> Granted(LicenseData license) =>
        license.Features.Select(f => f.Trim().ToLowerInvariant()).Where(All.Contains).ToHashSet();
}

/// <summary>What each package includes (the licence generator's Basic / Standard / Pro buttons).</summary>
public static class LicensePackages
{
    public const string Basic = "Basic";
    public const string Standard = "Standard";
    public const string Pro = "Pro";
    /// <summary>Edition name when the ticked modules match no package.</summary>
    public const string Custom = "Custom";

    public static readonly IReadOnlyList<string> All = [Basic, Standard, Pro];

    public static IReadOnlyList<string> Modules(string package) => package switch
    {
        // Small school: students, fees and attendance.
        Basic => [LicenseModules.Attendance],
        // Most schools: + exams and result cards.
        Standard => [LicenseModules.Attendance, LicenseModules.Exams],
        // Everything: + SMS and payroll.
        Pro => [.. LicenseModules.All],
        _ => [],
    };

    public static string Describe(string package) => package switch
    {
        Basic => "Students, fees, attendance",
        Standard => "Basic + exams & result cards",
        Pro => "Everything: + SMS, staff attendance & salaries",
        _ => "",
    };

    /// <summary>The package these modules make up exactly, or <see cref="Custom"/>.</summary>
    public static string Matching(IEnumerable<string> modules)
    {
        var set = modules.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return All.FirstOrDefault(p => set.SetEquals(Modules(p))) ?? Custom;
    }
}
