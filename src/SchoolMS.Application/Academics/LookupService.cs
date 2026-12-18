using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Domain.Staffing;

namespace SchoolMS.Application.Academics;

public sealed record LookupItem(Guid Id, string Name);

public sealed record SectionLookup(Guid Id, Guid ClassId, string ClassName, int ClassOrder, string SectionName)
{
    public string Label => $"{ClassName} - {SectionName}";
}

/// <summary>Small lists for dropdowns.</summary>
public sealed class LookupService(IAppDbContextFactory dbFactory)
{
    public async Task<IReadOnlyList<LookupItem>> SessionsAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.AcademicSessions.AsNoTracking().OrderByDescending(s => s.StartDate).Select(s => new LookupItem(s.Id, s.Name)).ToListAsync(ct);
    }

    /// <summary>The active session, or the latest one when none is marked active.</summary>
    public async Task<Guid?> ActiveSessionIdAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.AcademicSessions.AsNoTracking().OrderByDescending(s => s.IsActive).ThenByDescending(s => s.StartDate)
            .Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<LookupItem>> ClassesAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.Classes.AsNoTracking().OrderBy(c => c.DisplayOrder).Select(c => new LookupItem(c.Id, c.Name)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SectionLookup>> SectionsAsync(Guid? classId = null, IReadOnlySet<Guid>? only = null, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var q = db.Sections.AsNoTracking();
        if (classId is { } c) q = q.Where(s => s.ClassId == c);
        var list = await q.OrderBy(s => s.Class!.DisplayOrder).ThenBy(s => s.Name)
            .Select(s => new SectionLookup(s.Id, s.ClassId, s.Class!.Name, s.Class.DisplayOrder, s.Name)).ToListAsync(ct);
        return only is null ? list : list.Where(s => only.Contains(s.Id)).ToList();
    }

    public async Task<IReadOnlyList<LookupItem>> SubjectsAsync(Guid? classId = null, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        if (classId is { } c)
        {
            return await db.ClassSubjects.AsNoTracking().Where(x => x.ClassId == c).OrderBy(x => x.Subject!.Name)
                .Select(x => new LookupItem(x.SubjectId, x.Subject!.Name)).ToListAsync(ct);
        }
        return await db.Subjects.AsNoTracking().OrderBy(s => s.Name).Select(s => new LookupItem(s.Id, s.Name)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<LookupItem>> TeachersAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.Staff.AsNoTracking().Where(s => s.IsTeacher && s.Status == StaffStatus.Active).OrderBy(s => s.FullName)
            .Select(s => new LookupItem(s.Id, s.FullName)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<LookupItem>> StaffAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.Staff.AsNoTracking().Where(s => s.Status == StaffStatus.Active).OrderBy(s => s.FullName)
            .Select(s => new LookupItem(s.Id, s.FullName)).ToListAsync(ct);
    }
}
