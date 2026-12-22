using SchoolMS.Licensing;

namespace SchoolMS.Infrastructure.Licensing;

/// <summary>
/// Development only (Licensing:DevUnlimited): always Valid, no student limit, activation switched off.
/// All modules, unless <c>Licensing:DevModules</c> lists some (module names, or a package: Basic, Standard, Pro).
/// </summary>
public sealed class UnlimitedLicenseService(string? devModules = null) : ILicenseService, ILicenseActivation
{
    public IReadOnlySet<string> Modules { get; } = ParseModules(devModules);

    private static HashSet<string> ParseModules(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return LicenseModules.All.ToHashSet();
        var parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.SelectMany(p => LicensePackages.All.FirstOrDefault(k => k.Equals(p, StringComparison.OrdinalIgnoreCase)) is { } package
                ? LicensePackages.Modules(package)
                : [p.ToLowerInvariant()])
            .Where(LicenseModules.All.Contains)
            .ToHashSet();
    }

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
