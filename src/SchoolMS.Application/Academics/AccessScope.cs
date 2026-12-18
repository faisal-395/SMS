using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Security;

namespace SchoolMS.Application.Academics;

/// <summary>
/// Teachers only see the sections and subjects assigned to them (plus sections where they are
/// class teacher). Everyone else is unrestricted.
/// </summary>
public sealed class AccessScope(ICurrentUser user, IAppDbContextFactory dbFactory)
{
    public bool IsRestricted =>
        user.IsInRole(Roles.Teacher) &&
        !user.IsInRole(Roles.Admin) && !user.IsInRole(Roles.Principal) &&
        !user.IsInRole(Roles.Accountant) && !user.IsInRole(Roles.Vendor);

    /// <summary>Null means "all sections".</summary>
    public async Task<HashSet<Guid>?> AllowedSectionIdsAsync(Guid sessionId, CancellationToken ct = default)
    {
        if (!IsRestricted) return null;
        if (user.StaffId is not { } staffId) return [];
        await using var db = dbFactory.Create();
        var assigned = await db.TeacherAssignments.Where(t => t.SessionId == sessionId && t.StaffId == staffId).Select(t => t.SectionId).ToListAsync(ct);
        var classTeacher = await db.Sections.Where(s => s.ClassTeacherId == staffId).Select(s => s.Id).ToListAsync(ct);
        return [.. assigned, .. classTeacher];
    }

    /// <summary>Null means "all subjects" for the section.</summary>
    public async Task<HashSet<Guid>?> AllowedSubjectIdsAsync(Guid sessionId, Guid sectionId, CancellationToken ct = default)
    {
        if (!IsRestricted) return null;
        if (user.StaffId is not { } staffId) return [];
        await using var db = dbFactory.Create();
        return (await db.TeacherAssignments
            .Where(t => t.SessionId == sessionId && t.SectionId == sectionId && t.StaffId == staffId)
            .Select(t => t.SubjectId).ToListAsync(ct)).ToHashSet();
    }

    public async Task EnsureSectionAsync(Guid sessionId, Guid sectionId, CancellationToken ct = default)
    {
        var allowed = await AllowedSectionIdsAsync(sessionId, ct);
        if (allowed is not null && !allowed.Contains(sectionId)) throw new Common.ForbiddenException();
    }

    /// <summary>
    /// For lookups by student id (photo, documents): a teacher may only reach students enrolled
    /// in one of their sections in the active session.
    /// </summary>
    public async Task EnsureStudentAsync(Guid studentId, CancellationToken ct = default)
    {
        if (!IsRestricted) return;
        await using var db = dbFactory.Create();
        var current = await db.Enrollments.AsNoTracking()
            .Where(e => e.StudentId == studentId && e.Session!.IsActive)
            .Select(e => new { e.SessionId, e.SectionId }).FirstOrDefaultAsync(ct);
        if (current is null) throw new Common.ForbiddenException();
        await EnsureSectionAsync(current.SessionId, current.SectionId, ct);
    }

    public async Task EnsureSubjectAsync(Guid sessionId, Guid sectionId, Guid subjectId, CancellationToken ct = default)
    {
        var allowed = await AllowedSubjectIdsAsync(sessionId, sectionId, ct);
        if (allowed is not null && !allowed.Contains(subjectId)) throw new Common.ForbiddenException();
    }
}
