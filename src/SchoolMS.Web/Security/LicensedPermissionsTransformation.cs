using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using SchoolMS.Application.Security;
using SchoolMS.Licensing;

namespace SchoolMS.Web.Security;

/// <summary>
/// Removes the permissions of modules the licence does not include, on every request and when a Blazor circuit starts.
/// Everything that checks permissions (page policies, the menu, buttons, downloads and services) then agrees, and a
/// new licence takes effect on the next page load without signing in again.
/// </summary>
public sealed class LicensedPermissionsTransformation(ILicenseService license) : IClaimsTransformation
{
    public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true) return Task.FromResult(principal);
        var modules = license.Modules;
        if (modules.Count == LicenseModules.All.Count) return Task.FromResult(principal);

        bool Blocked(Claim c) => c.Type == Permissions.ClaimType && !ModulePermissions.IsLicensed(c.Value, modules);
        if (!principal.Claims.Any(Blocked)) return Task.FromResult(principal);

        // A new principal: the original may be shared (e.g. cached by the cookie handler) and must not change.
        var copy = new ClaimsPrincipal(principal.Identities.Select(i =>
            new ClaimsIdentity(i.Claims.Where(c => !Blocked(c)).Select(c => c.Clone()), i.AuthenticationType, i.NameClaimType, i.RoleClaimType)));
        return Task.FromResult(copy);
    }
}
