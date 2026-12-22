using SchoolMS.Application.Abstractions;
using SchoolMS.Licensing;

namespace SchoolMS.Tests.TestSupport;

public sealed class FakeCurrentSchool(Guid schoolId) : ICurrentSchool
{
    public Guid SchoolId { get; set; } = schoolId;
    public SchoolInfo? School => new(SchoolId, "Test School", "Address", "0300", null, "Principal", null, null);
    public Task RefreshAsync(CancellationToken ct = default) => Task.CompletedTask;
}

public sealed class FakeCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; } = Guid.CreateVersion7();
    public string UserName { get; set; } = "tester";
    public bool IsAuthenticated => true;
    public Guid? StaffId { get; set; }
    public HashSet<string> Roles { get; } = [];
    public HashSet<string> Permissions { get; } = [];
    /// <summary>When true every permission check passes.</summary>
    public bool AllPermissions { get; set; } = true;
    public bool IsInRole(string role) => Roles.Contains(role);
    public bool HasPermission(string permission) => AllPermissions || Permissions.Contains(permission);
}

public sealed class FakeLicense : ILicenseService
{
    public LicenseStatus Status { get; set; } = LicenseStatus.Valid;
    public int MaxStudents { get; set; } = int.MaxValue;
    public DateOnly? ExpiresOn { get; set; }
    public string? SchoolName => "Test School";
    public string? Message => null;
    public IReadOnlySet<string> Modules { get; set; } = LicenseModules.All.ToHashSet();
    public Task RefreshAsync(CancellationToken ct = default) => Task.CompletedTask;
}

public sealed class FixedClock(DateTime utcNow) : IClock
{
    public DateTime UtcNow { get; set; } = utcNow;
    public DateOnly Today => DateOnly.FromDateTime(ToLocal(UtcNow));
    public DateTime ToLocal(DateTime utc) => utc.AddHours(5);
}
