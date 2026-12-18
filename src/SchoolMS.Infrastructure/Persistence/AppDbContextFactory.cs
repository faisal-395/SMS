using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Licensing;

namespace SchoolMS.Infrastructure.Persistence;

/// <summary>
/// Creates short-lived contexts bound to the current school and user. Scoped, so each Blazor
/// circuit or request gets the right user for audit columns.
/// </summary>
public sealed class AppDbContextFactory(
    DbContextOptions<AppDbContext> options,
    ICurrentSchool currentSchool,
    ICurrentUser currentUser,
    ILicenseService license,
    IClock clock) : IDbContextFactory<AppDbContext>, IAppDbContextFactory
{
    public AppDbContext CreateDbContext() => new(options, currentSchool, currentUser, license, clock);

    IAppDbContext IAppDbContextFactory.Create() => CreateDbContext();
}
