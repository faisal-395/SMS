namespace SchoolMS.Licensing;

public sealed record ActivationResult(bool Success, string Message);

/// <summary>What the Activation page needs: this computer's ID, the current licence, and installing a new one.</summary>
public interface ILicenseActivation
{
    string MachineId { get; }
    LicenseData? Current { get; }
    /// <summary>Verifies the licence text (signature, machine, dates) and, if it is usable, saves it as data/license.lic.</summary>
    Task<ActivationResult> ActivateAsync(string licenseText, CancellationToken ct = default);
}
