namespace SchoolMS.Licensing;

public enum LicenseStatus
{
    Valid,
    ExpiringSoon,
    Expired,
    Invalid,
}

public interface ILicenseService
{
    LicenseStatus Status { get; }
    int MaxStudents { get; }
    DateOnly? ExpiresOn { get; }
    string? SchoolName { get; }
    /// <summary>Human readable reason when Invalid/Expired.</summary>
    string? Message { get; }

    /// <summary>True when the app must refuse writes (Expired or Invalid).</summary>
    bool IsReadOnly => Status is LicenseStatus.Expired or LicenseStatus.Invalid;

    /// <summary>
    /// Modules this school may use (<see cref="LicenseModules"/>). Without a genuine licence every module stays
    /// visible, read-only, so a school is never locked out of viewing its own data.
    /// </summary>
    IReadOnlySet<string> Modules => LicenseModules.All.ToHashSet();

    /// <summary>True while SchoolMS runs on its free trial (no licence activated yet).</summary>
    bool IsTrial => false;

    /// <summary>Last day of the trial (also once it has ended); null when a licence is installed.</summary>
    DateOnly? TrialEndsOn => null;

    bool HasModule(string module) => Modules.Contains(module);

    /// <summary>Re-read and verify the licence (startup, daily, after activation).</summary>
    Task RefreshAsync(CancellationToken ct = default);
}

/// <summary>Thrown when something tries to save data while the licence is expired or invalid.</summary>
public class LicenseReadOnlyException()
    : InvalidOperationException("The licence has expired or is invalid. SchoolMS is in read-only mode: you can view and print, but not save changes.");
