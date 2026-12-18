using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolMS.Application.Abstractions;

namespace SchoolMS.Infrastructure.Services;

/// <summary>On-prem: there is exactly one School row. It is read once and cached.</summary>
public sealed class SingleSchoolProvider(IServiceScopeFactory scopes) : ICurrentSchool
{
    private volatile SchoolInfo? _school;

    public Guid SchoolId => _school?.Id ?? Guid.Empty;
    public SchoolInfo? School => _school;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        await using var db = scope.ServiceProvider.GetRequiredService<IAppDbContextFactory>().Create();
        // System code: the tenant is not known until this row is read.
        _school = await db.Schools.IgnoreQueryFilters()
            .Where(s => !s.IsDeleted)
            .OrderBy(s => s.CreatedAt)
            .Select(s => new SchoolInfo(s.Id, s.Name, s.Address, s.Phone, s.Email, s.PrincipalName, s.RegistrationNo, s.LogoPath))
            .FirstOrDefaultAsync(ct);
    }
}
