namespace SchoolMS.Application.Abstractions;

/// <summary>Snapshot of the school profile used for headers, printing and scoping.</summary>
public sealed record SchoolInfo(
    Guid Id,
    string Name,
    string? Address,
    string? Phone,
    string? Email,
    string? PrincipalName,
    string? RegistrationNo,
    string? LogoPath);

public interface ICurrentSchool
{
    /// <summary>The school all queries are scoped to. Guid.Empty before first-run setup.</summary>
    Guid SchoolId { get; }
    SchoolInfo? School { get; }
    bool IsConfigured => School is not null;

    /// <summary>Reload from the database (after setup or a profile edit).</summary>
    Task RefreshAsync(CancellationToken ct = default);
}
