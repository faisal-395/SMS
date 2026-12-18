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

    /// <summary>Re-read and verify the licence (startup, daily, after activation).</summary>
    Task RefreshAsync(CancellationToken ct = default);
}

/// <summary>Thrown when something tries to save data while the licence is expired or invalid.</summary>
public class LicenseReadOnlyException()
    : InvalidOperationException("The licence has expired or is invalid. SchoolMS is in read-only mode: you can view and print, but not save changes.");
