using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SchoolMS.Domain.Common;
using SchoolMS.Licensing;

namespace SchoolMS.Infrastructure.Persistence.Interceptors;

/// <summary>Blocks business writes when the licence is Expired or Invalid. Viewing and printing keep working.</summary>
public sealed class LicenseReadOnlyInterceptor(ILicenseService license) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Check(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Check(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Check(DbContext? context)
    {
        if (context is null || !license.IsReadOnly) return;
        context.ChangeTracker.DetectChanges();
        var blocked = context.ChangeTracker.Entries<BaseEntity>().Any(e =>
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted &&
            e.Entity is not IAlwaysWritable);
        if (blocked) throw new LicenseReadOnlyException();
    }
}
