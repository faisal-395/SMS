using SchoolMS.Licensing;

namespace SchoolMS.Infrastructure.Licensing;

/// <summary>Development only (Licensing:DevUnlimited): always Valid, no student limit, activation switched off.</summary>
public sealed class UnlimitedLicenseService : ILicenseService, ILicenseActivation
{
    private readonly Lazy<string> _machineId = new(SchoolMS.Licensing.MachineId.ForThisComputer);

    public LicenseStatus Status => LicenseStatus.Valid;
    public int MaxStudents => int.MaxValue;
    public DateOnly? ExpiresOn => null;
    public string? SchoolName => null;
    public string? Message => null;
    public string MachineId => _machineId.Value;
    public LicenseData? Current => null;
    public Task RefreshAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task<ActivationResult> ActivateAsync(string licenseText, CancellationToken ct = default) =>
        Task.FromResult(new ActivationResult(false, "Licensing is switched off in development (Licensing:DevUnlimited)."));
}
