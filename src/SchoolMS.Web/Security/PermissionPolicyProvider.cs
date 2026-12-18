using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using SchoolMS.Application.Security;

namespace SchoolMS.Web.Security;

/// <summary>Turns any policy name starting with "Permissions." into a "has permission claim" policy.</summary>
public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
{
    private readonly ConcurrentDictionary<string, AuthorizationPolicy> _cache = new();

    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!Permissions.IsPermission(policyName)) return await base.GetPolicyAsync(policyName);
        return _cache.GetOrAdd(policyName, name => new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireClaim(Permissions.ClaimType, name)
            .Build());
    }
}
