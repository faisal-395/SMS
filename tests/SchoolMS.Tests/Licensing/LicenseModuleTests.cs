using System.Security.Claims;
using FluentAssertions;
using SchoolMS.Application.Security;
using SchoolMS.Licensing;
using SchoolMS.Tests.TestSupport;
using SchoolMS.Web.Security;

namespace SchoolMS.Tests.Licensing;

public sealed class LicenseModuleTests
{
    private static LicenseData Licence(params string[] features) =>
        new("Test School", "7K2M-QX9D-4HTR-B8NW", "Standard", 500, new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1), features);

    [Fact]
    public void Packages_build_on_each_other_and_are_recognised_from_their_modules()
    {
        LicensePackages.Modules(LicensePackages.Basic).Should().BeSubsetOf(LicensePackages.Modules(LicensePackages.Standard));
        LicensePackages.Modules(LicensePackages.Standard).Should().BeSubsetOf(LicensePackages.Modules(LicensePackages.Pro));
        LicensePackages.Modules(LicensePackages.Pro).Should().BeEquivalentTo(LicenseModules.All);
        foreach (var p in LicensePackages.All) LicensePackages.Matching(LicensePackages.Modules(p)).Should().Be(p);
        LicensePackages.Matching([LicenseModules.Sms]).Should().Be(LicensePackages.Custom);
        LicensePackages.Matching([]).Should().Be(LicensePackages.Custom);
    }

    [Fact]
    public void A_licence_grants_only_known_modules_whatever_the_case()
    {
        LicenseModules.Granted(Licence(" Exams", "SMS", "teleport")).Should().BeEquivalentTo([LicenseModules.Exams, LicenseModules.Sms]);
        LicenseModules.Granted(Licence()).Should().BeEmpty();
    }

    [Fact]
    public void Every_module_controls_some_permissions_and_core_permissions_belong_to_none()
    {
        foreach (var m in LicenseModules.All) ModulePermissions.Of(m).Should().NotBeEmpty(m);
        ModulePermissions.ModuleOf(Permissions.Exams.EnterMarks).Should().Be(LicenseModules.Exams);
        ModulePermissions.ModuleOf(Permissions.Attendance.Holidays).Should().Be(LicenseModules.Attendance);
        ModulePermissions.ModuleOf(Permissions.Staff.Attendance).Should().Be(LicenseModules.Payroll);
        foreach (var core in new[] { Permissions.Students.Admit, Permissions.Fees.Collect, Permissions.Staff.View, Permissions.Admin.Backup, Permissions.Admin.License, Permissions.Reports.View })
            ModulePermissions.ModuleOf(core).Should().BeNull(core);
    }

    [Fact]
    public async Task Permissions_of_unlicensed_modules_are_removed_from_the_user()
    {
        var license = new FakeLicense { Modules = new HashSet<string> { LicenseModules.Attendance } };
        var identity = new ClaimsIdentity(Permissions.All.Select(p => new Claim(Permissions.ClaimType, p)).Append(new Claim(ClaimTypes.Name, "admin")), "test");
        var original = new ClaimsPrincipal(identity);

        var user = await new LicensedPermissionsTransformation(license).TransformAsync(original);

        user.HasClaim(Permissions.ClaimType, Permissions.Attendance.Mark).Should().BeTrue();
        user.HasClaim(Permissions.ClaimType, Permissions.Fees.Collect).Should().BeTrue();
        user.HasClaim(Permissions.ClaimType, Permissions.Staff.View).Should().BeTrue();
        user.HasClaim(Permissions.ClaimType, Permissions.Exams.EnterMarks).Should().BeFalse();
        user.HasClaim(Permissions.ClaimType, Permissions.Sms.Send).Should().BeFalse();
        user.HasClaim(Permissions.ClaimType, Permissions.Payroll.Manage).Should().BeFalse();
        user.HasClaim(Permissions.ClaimType, Permissions.Staff.Attendance).Should().BeFalse();
        user.Identity!.Name.Should().Be("admin");
        original.HasClaim(Permissions.ClaimType, Permissions.Exams.EnterMarks).Should().BeTrue("the cached principal is not changed");

        license.Modules = LicenseModules.All.ToHashSet();
        (await new LicensedPermissionsTransformation(license).TransformAsync(original)).Should().BeSameAs(original);
    }
}
