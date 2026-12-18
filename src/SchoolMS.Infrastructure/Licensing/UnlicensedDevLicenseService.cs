using SchoolMS.Licensing;

namespace SchoolMS.Infrastructure.Licensing;

/// <summary>Placeholder until Phase 8: always Valid, no student limit.</summary>
public sealed class UnlimitedLicenseService : ILicenseService
{
    public LicenseStatus Status => LicenseStatus.Valid;
    public int MaxStudents => int.MaxValue;
    public DateOnly? ExpiresOn => null;
    public string? SchoolName => null;
    public string? Message => null;
    public Task RefreshAsync(CancellationToken ct = default) => Task.CompletedTask;
}
