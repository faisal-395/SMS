using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using SchoolMS.Domain.Auditing;
using SchoolMS.Domain.Schools;

namespace SchoolMS.Application.Abstractions;

/// <summary>
/// The EF Core unit of work as seen by Application services. Always obtain one from
/// <see cref="IAppDbContextFactory"/> and dispose it when the operation ends.
/// </summary>
public partial interface IAppDbContext : IDisposable, IAsyncDisposable
{
    DbSet<School> Schools { get; }
    DbSet<AuditLog> AuditLogs { get; }

    DatabaseFacade Database { get; }
    DbSet<T> Set<T>() where T : class;
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IAppDbContextFactory
{
    /// <summary>Creates a short-lived context scoped to the current school and user.</summary>
    IAppDbContext Create();
}
