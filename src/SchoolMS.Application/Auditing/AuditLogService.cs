using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;

namespace SchoolMS.Application.Auditing;

public sealed record AuditLogRow(Guid Id, DateTime Timestamp, string? UserName, string EntityName, Guid EntityId, string Action, string? OldValues, string? NewValues);

public sealed record AuditLogFilter(string? EntityName = null, string? UserName = null, DateOnly? From = null, DateOnly? To = null, Guid? EntityId = null);

public sealed class AuditLogService(IAppDbContextFactory dbFactory)
{
    public async Task<PagedResult<AuditLogRow>> QueryAsync(AuditLogFilter filter, PageRequest page, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var q = db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.EntityName)) q = q.Where(a => a.EntityName == filter.EntityName);
        if (!string.IsNullOrWhiteSpace(filter.UserName)) q = q.Where(a => a.UserName != null && a.UserName.ToLower().Contains(filter.UserName.ToLower()));
        if (filter.EntityId is { } id) q = q.Where(a => a.EntityId == id);
        if (filter.From is { } from) { var f = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(-5); q = q.Where(a => a.Timestamp >= f); }
        if (filter.To is { } to) { var t = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(-5); q = q.Where(a => a.Timestamp < t); }

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(a => a.Timestamp)
            .Page(page)
            .Select(a => new AuditLogRow(a.Id, a.Timestamp, a.UserName, a.EntityName, a.EntityId, a.Action, a.OldValues, a.NewValues))
            .ToListAsync(ct);
        return new PagedResult<AuditLogRow>(items, total);
    }

    public async Task<IReadOnlyList<string>> EntityNamesAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.AuditLogs.Select(a => a.EntityName).Distinct().OrderBy(n => n).ToListAsync(ct);
    }
}
