using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SchoolMS.Application.Abstractions;
using SchoolMS.Domain.Auditing;
using SchoolMS.Domain.Common;

namespace SchoolMS.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Stamps audit columns, turns deletes into soft deletes, and writes AuditLog rows
/// for entities marked <see cref="IAuditable"/> (fees, payments, marks, students).
/// </summary>
public sealed class AuditSaveChangesInterceptor(ICurrentUser user, ICurrentSchool school, IClock clock) : SaveChangesInterceptor
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is not null) Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null) Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Apply(DbContext context)
    {
        context.ChangeTracker.DetectChanges();
        var now = clock.UtcNow;
        var userName = user.UserName;
        var logs = new List<AuditLog>();

        foreach (var entry in context.ChangeTracker.Entries<BaseEntity>().ToList())
        {
            if (entry.Entity is IAppendOnly) GuardAppendOnly(entry);
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = now;
                    entry.Entity.CreatedBy ??= userName;
                    if (entry.Entity.SchoolId == Guid.Empty) entry.Entity.SchoolId = school.SchoolId;
                    break;
                case EntityState.Modified:
                    entry.Entity.UpdatedAt = now;
                    entry.Entity.UpdatedBy = userName;
                    break;
                case EntityState.Deleted:
                    // Soft delete only.
                    entry.State = EntityState.Modified;
                    entry.Entity.IsDeleted = true;
                    entry.Entity.UpdatedAt = now;
                    entry.Entity.UpdatedBy = userName;
                    break;
                default:
                    continue;
            }

            if (entry.Entity is IAuditable) logs.Add(BuildLog(entry, userName, now));
        }

        if (logs.Count > 0) context.Set<AuditLog>().AddRange(logs);
    }

    private static void GuardAppendOnly(EntityEntry<BaseEntity> entry)
    {
        if (entry.State == EntityState.Deleted)
            throw new InvalidOperationException($"{entry.Metadata.ClrType.Name} rows cannot be deleted.");
        if (entry.State != EntityState.Modified) return;
        var allowed = (IReadOnlySet<string>)entry.Metadata.ClrType
            .GetProperty("AllowedUpdates", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        var changed = entry.Properties.Where(p => p.IsModified && !allowed.Contains(p.Metadata.Name)).Select(p => p.Metadata.Name).ToList();
        if (changed.Count > 0)
            throw new InvalidOperationException($"{entry.Metadata.ClrType.Name} rows cannot be edited ({string.Join(", ", changed)}).");
    }

    private static readonly HashSet<string> SkipProps =
        [nameof(BaseEntity.CreatedAt), nameof(BaseEntity.CreatedBy), nameof(BaseEntity.UpdatedAt), nameof(BaseEntity.UpdatedBy)];

    private static AuditLog BuildLog(EntityEntry<BaseEntity> entry, string userName, DateTime now)
    {
        var added = entry.State == EntityState.Added;
        var deleted = !added && entry.Property(nameof(BaseEntity.IsDeleted)).IsModified && entry.Entity.IsDeleted;
        var oldValues = new Dictionary<string, object?>();
        var newValues = new Dictionary<string, object?>();

        foreach (var prop in entry.Properties)
        {
            var name = prop.Metadata.Name;
            if (SkipProps.Contains(name)) continue;
            if (added)
            {
                newValues[name] = prop.CurrentValue;
            }
            else if (prop.IsModified && !Equals(prop.OriginalValue, prop.CurrentValue))
            {
                oldValues[name] = prop.OriginalValue;
                newValues[name] = prop.CurrentValue;
            }
        }

        return new AuditLog
        {
            SchoolId = entry.Entity.SchoolId,
            UserName = userName,
            EntityName = entry.Metadata.ClrType.Name,
            EntityId = entry.Entity.Id,
            Action = added ? "Added" : deleted ? "Deleted" : "Modified",
            OldValues = oldValues.Count == 0 ? null : JsonSerializer.Serialize(oldValues, Json),
            NewValues = newValues.Count == 0 ? null : JsonSerializer.Serialize(newValues, Json),
            Timestamp = now,
            CreatedAt = now,
            CreatedBy = userName,
        };
    }
}
