using SchoolMS.Application.Abstractions;

namespace SchoolMS.Application.Common;

public static class Guard
{
    /// <summary>Defence in depth: services re-check the permission the page already required.</summary>
    public static void Demand(this ICurrentUser user, string permission)
    {
        if (!user.HasPermission(permission)) throw new ForbiddenException();
    }

    public static string? Clean(this string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
