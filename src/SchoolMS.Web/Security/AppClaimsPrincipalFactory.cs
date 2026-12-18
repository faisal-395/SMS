using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SchoolMS.Infrastructure.Identity;

namespace SchoolMS.Web.Security;

public sealed class AppClaimsPrincipalFactory(
    UserManager<ApplicationUser> userManager,
    RoleManager<ApplicationRole> roleManager,
    IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<ApplicationUser, ApplicationRole>(userManager, roleManager, options)
{
    public const string FullNameClaim = "full_name";
    public const string StaffIdClaim = "staff_id";

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(FullNameClaim, string.IsNullOrWhiteSpace(user.FullName) ? user.UserName ?? "" : user.FullName));
        if (user.StaffId is { } staffId) identity.AddClaim(new Claim(StaffIdClaim, staffId.ToString()));
        return identity;
    }
}
