using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Infrastructure.Identity;

namespace SchoolMS.Infrastructure.Services;

/// <summary>
/// Identity operations. Each call uses its own DI scope so the Identity DbContext is short-lived
/// (safe inside a long-running Blazor circuit).
/// </summary>
public sealed class IdentityService(IServiceScopeFactory scopes, ICurrentSchool currentSchool) : IIdentityService
{
    public async Task<bool> AnyUsersAsync(CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        return await users.Users.AnyAsync(ct);
    }

    public async Task EnsureRolesAsync(CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        foreach (var name in Roles.All)
        {
            var role = await roles.FindByNameAsync(name);
            if (role is null)
            {
                role = new ApplicationRole(name);
                Check(await roles.CreateAsync(role));
            }

            // Add any default permissions the role is missing (new permissions appear in later releases).
            var existing = (await roles.GetClaimsAsync(role))
                .Where(c => c.Type == Permissions.ClaimType).Select(c => c.Value).ToHashSet();
            foreach (var permission in RolePermissions.Defaults[name].Where(p => !existing.Contains(p)))
            {
                Check(await roles.AddClaimAsync(role, new Claim(Permissions.ClaimType, permission)));
            }
        }
    }

    public async Task<Guid> CreateUserAsync(Guid schoolId, string userName, string fullName, string? email, string password,
        IEnumerable<string> roles, Guid? staffId = null, CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            SchoolId = schoolId,
            UserName = userName,
            FullName = fullName,
            Email = string.IsNullOrWhiteSpace(email) ? null : email,
            EmailConfirmed = true,
            StaffId = staffId,
        };
        Check(await users.CreateAsync(user, password));
        Check(await users.AddToRolesAsync(user, roles.Where(r => Roles.All.Contains(r)).Distinct()));
        return user.Id;
    }

    public async Task<IReadOnlyList<UserSummary>> ListUsersAsync(CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Persistence.AppDbContext>();
        var schoolId = currentSchool.SchoolId;
        var users = await db.Users.Where(u => u.SchoolId == schoolId).OrderBy(u => u.UserName).ToListAsync(ct);
        var roleMap = await (from ur in db.UserRoles
                             join r in db.Roles on ur.RoleId equals r.Id
                             select new { ur.UserId, r.Name }).ToListAsync(ct);
        return users
            .Select(u => new UserSummary(u.Id, u.UserName!, u.FullName, u.Email,
                roleMap.Where(m => m.UserId == u.Id).Select(m => m.Name!).ToList(), u.IsActive, u.StaffId))
            // The vendor support account is hidden from schools.
            .Where(u => !u.Roles.Contains(Roles.Vendor))
            .ToList();
    }

    public async Task UpdateUserAsync(Guid userId, string fullName, string? email, IEnumerable<string> roles, bool isActive, Guid? staffId, CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new NotFoundException("User");
        var wanted = roles.Where(r => Roles.Assignable.Contains(r)).Distinct().ToList();
        var current = await users.GetRolesAsync(user);

        if (current.Contains(Roles.Admin) && (!wanted.Contains(Roles.Admin) || !isActive))
        {
            var admins = await users.GetUsersInRoleAsync(Roles.Admin);
            if (admins.Count(a => a.IsActive) <= 1)
                throw new BusinessRuleException("At least one active Admin user is required.");
        }

        user.FullName = fullName;
        user.Email = string.IsNullOrWhiteSpace(email) ? null : email;
        user.IsActive = isActive;
        user.StaffId = staffId;
        // Deactivated users are locked out indefinitely.
        user.LockoutEnabled = true;
        user.LockoutEnd = isActive ? null : DateTimeOffset.MaxValue;
        Check(await users.UpdateAsync(user));

        var assignableCurrent = current.Where(r => Roles.Assignable.Contains(r)).ToList();
        Check(await users.RemoveFromRolesAsync(user, assignableCurrent.Except(wanted)));
        Check(await users.AddToRolesAsync(user, wanted.Except(assignableCurrent)));
        Check(await users.UpdateSecurityStampAsync(user));
    }

    public async Task ResetPasswordAsync(Guid userId, string newPassword, CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new NotFoundException("User");
        var token = await users.GeneratePasswordResetTokenAsync(user);
        Check(await users.ResetPasswordAsync(user, token, newPassword));
    }

    public async Task ChangeOwnPasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new NotFoundException("User");
        Check(await users.ChangePasswordAsync(user, currentPassword, newPassword));
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new BusinessRuleException(string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}
