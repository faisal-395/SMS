namespace SchoolMS.Application.Abstractions;

public sealed record UserSummary(Guid Id, string UserName, string FullName, string? Email, IReadOnlyList<string> Roles, bool IsActive, Guid? StaffId);

/// <summary>User administration, implemented over ASP.NET Core Identity in Infrastructure.</summary>
public interface IIdentityService
{
    Task<bool> AnyUsersAsync(CancellationToken ct = default);
    Task EnsureRolesAsync(CancellationToken ct = default);
    Task<Guid> CreateUserAsync(Guid schoolId, string userName, string fullName, string? email, string password, IEnumerable<string> roles, Guid? staffId = null, CancellationToken ct = default);
    Task<IReadOnlyList<UserSummary>> ListUsersAsync(CancellationToken ct = default);
    Task UpdateUserAsync(Guid userId, string fullName, string? email, IEnumerable<string> roles, bool isActive, Guid? staffId, CancellationToken ct = default);
    Task ResetPasswordAsync(Guid userId, string newPassword, CancellationToken ct = default);
    Task ChangeOwnPasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken ct = default);
}
