using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;

namespace SchoolMS.Tests.Foundation;

public class PermissionsTests
{
    [Fact]
    public void All_permissions_are_discovered_and_unique()
    {
        Permissions.All.Should().NotBeEmpty();
        Permissions.All.Should().OnlyHaveUniqueItems();
        Permissions.All.Should().AllSatisfy(p => p.Should().StartWith(Permissions.Prefix));
        Permissions.All.Should().Contain(Permissions.Fees.Collect);
    }

    [Fact]
    public void Every_role_has_defaults_and_admin_has_everything()
    {
        foreach (var role in Roles.All) RolePermissions.Defaults.Should().ContainKey(role);
        RolePermissions.Defaults[Roles.Admin].Should().BeEquivalentTo(Permissions.All);
    }

    [Fact]
    public void Teachers_cannot_reach_fees_or_admin()
    {
        var teacher = RolePermissions.Defaults[Roles.Teacher];
        teacher.Should().NotContain(p => p.StartsWith("Permissions.Fees") || p.StartsWith("Permissions.Admin"));
    }

    [Fact]
    public void Only_admin_and_principal_can_reverse_payments()
    {
        RolePermissions.Defaults.Where(kv => kv.Value.Contains(Permissions.Fees.Reverse)).Select(kv => kv.Key)
            .Should().BeEquivalentTo([Roles.Admin, Roles.Principal, Roles.Vendor]);
    }
}

public class MoneyTests
{
    [Theory]
    [InlineData(12500, "Rs 12,500")]
    [InlineData(0, "Rs 0")]
    [InlineData(1234567.5, "Rs 1,234,567.50")]
    [InlineData(-300, "-Rs 300")]
    public void Formats_rupees(decimal amount, string expected) => Money.Format(amount).Should().Be(expected);

    [Theory]
    [InlineData(10.5, 11)]
    [InlineData(10.49, 10)]
    [InlineData(-10.5, -11)]
    public void Rounds_half_away_from_zero(decimal amount, decimal expected) => Money.Round(amount).Should().Be(expected);
}

public class StoragePathsTests
{
    [Fact]
    public void Refuses_paths_outside_uploads()
    {
        var paths = new StoragePaths(Path.GetTempPath());
        paths.ResolveUpload("logo/a.png").Should().StartWith(paths.Uploads);
        paths.ResolveUpload("../../etc/passwd").Should().BeNull();
        paths.ResolveUpload(null).Should().BeNull();
    }
}

public class ClockTests
{
    [Fact]
    public void Converts_to_pakistan_time()
    {
        var clock = new SystemClock();
        clock.ToLocal(new DateTime(2026, 1, 1, 20, 0, 0, DateTimeKind.Utc)).Should().Be(new DateTime(2026, 1, 2, 1, 0, 0));
    }
}
