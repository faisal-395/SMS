namespace SchoolMS.Application.Abstractions;

public interface ICurrentUser
{
    Guid? UserId { get; }
    /// <summary>User name for audit columns; "system" for background work.</summary>
    string UserName { get; }
    bool IsAuthenticated { get; }
    /// <summary>Linked staff record, if any (teachers).</summary>
    Guid? StaffId { get; }
    bool IsInRole(string role);
    bool HasPermission(string permission);
}
