namespace SchoolMS.Licensing;

public sealed record ActivationResult(bool Success, string Message);

/// <summary>What the Activation page needs: the current licence and installing a new one.</summary>
public interface ILicenseActivation
{
    LicenseData? Current { get; }
    /// <summary>Verifies the licence text (signature and dates) and, if it is usable, saves it as data/license.lic.</summary>
    Task<ActivationResult> ActivateAsync(string licenseText, CancellationToken ct = default);
}
