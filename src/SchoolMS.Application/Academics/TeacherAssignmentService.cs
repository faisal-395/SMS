using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Academics;

namespace SchoolMS.Application.Academics;

public sealed record TeacherAssignmentRow(
    Guid Id, Guid SessionId, Guid StaffId, string TeacherName, Guid ClassId, string ClassName, int ClassOrder,
    Guid SectionId, string SectionName, Guid SubjectId, string SubjectName)
{
    public string SectionLabel => $"{ClassName} - {SectionName}";
}

public sealed class TeacherAssignmentModel
{
    public Guid? Id { get; set; }
    public Guid SessionId { get; set; }
    public Guid StaffId { get; set; }
    public Guid SectionId { get; set; }
    public Guid SubjectId { get; set; }
}

public sealed class TeacherAssignmentValidator : AbstractValidator<TeacherAssignmentModel>
{
    public TeacherAssignmentValidator()
    {
        RuleFor(x => x.SessionId).NotEmpty();
        RuleFor(x => x.StaffId).NotEmpty().WithMessage("Select a teacher.");
        RuleFor(x => x.SectionId).NotEmpty().WithMessage("Select a section.");
        RuleFor(x => x.SubjectId).NotEmpty().WithMessage("Select a subject.");
    }
}

public sealed class TeacherAssignmentService(IAppDbContextFactory dbFactory, ICurrentUser user, IValidator<TeacherAssignmentModel> validator)
{
    public async Task<IReadOnlyList<TeacherAssignmentRow>> ListAsync(Guid sessionId, Guid? staffId = null, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var q = db.TeacherAssignments.AsNoTracking().Where(t => t.SessionId == sessionId);
        if (staffId is { } s) q = q.Where(t => t.StaffId == s);
        return await q
            .OrderBy(t => t.Section!.Class!.DisplayOrder).ThenBy(t => t.Section!.Name).ThenBy(t => t.Subject!.Name)
            .Select(t => new TeacherAssignmentRow(t.Id, t.SessionId, t.StaffId, t.Staff!.FullName,
                t.Section!.ClassId, t.Section.Class!.Name, t.Section.Class.DisplayOrder,
                t.SectionId, t.Section.Name, t.SubjectId, t.Subject!.Name))
            .ToListAsync(ct);
    }

    public async Task<Guid> SaveAsync(TeacherAssignmentModel model, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await validator.ValidateAndThrowAsync(model, ct);
        await using var db = dbFactory.Create();

        var section = await db.Sections.AsNoTracking().FirstOrDefaultAsync(s => s.Id == model.SectionId, ct) ?? throw new NotFoundException("Section");
        if (!await db.ClassSubjects.AnyAsync(cs => cs.ClassId == section.ClassId && cs.SubjectId == model.SubjectId, ct))
            throw new BusinessRuleException("This subject is not taught in that class. Map it on the Classes page first.");
        if (!await db.Staff.AnyAsync(s => s.Id == model.StaffId, ct)) throw new NotFoundException("Teacher");

        var clash = await db.TeacherAssignments.Where(t => t.SessionId == model.SessionId && t.SectionId == model.SectionId
                && t.SubjectId == model.SubjectId && t.Id != model.Id)
            .Select(t => t.Staff!.FullName).FirstOrDefaultAsync(ct);
        if (clash is not null) throw new BusinessRuleException($"{clash} already teaches this subject in this section.");

        TeacherAssignment entity;
        if (model.Id is { } id)
        {
            entity = await db.TeacherAssignments.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("Assignment");
        }
        else
        {
            entity = new TeacherAssignment();
            db.TeacherAssignments.Add(entity);
        }
        entity.SessionId = model.SessionId;
        entity.SectionId = model.SectionId;
        entity.SubjectId = model.SubjectId;
        entity.StaffId = model.StaffId;
        await db.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await using var db = dbFactory.Create();
        var entity = await db.TeacherAssignments.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("Assignment");
        db.TeacherAssignments.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Copies all assignments from one session to another (skipping ones that already exist).</summary>
    public async Task<int> CopyAsync(Guid fromSessionId, Guid toSessionId, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await using var db = dbFactory.Create();
        var source = await db.TeacherAssignments.AsNoTracking().Where(t => t.SessionId == fromSessionId).ToListAsync(ct);
        var existing = (await db.TeacherAssignments.Where(t => t.SessionId == toSessionId)
            .Select(t => new { t.SectionId, t.SubjectId }).ToListAsync(ct))
            .Select(x => (x.SectionId, x.SubjectId)).ToHashSet();
        var added = 0;
        foreach (var t in source.Where(t => !existing.Contains((t.SectionId, t.SubjectId))))
        {
            db.TeacherAssignments.Add(new TeacherAssignment { SessionId = toSessionId, SectionId = t.SectionId, SubjectId = t.SubjectId, StaffId = t.StaffId });
            added++;
        }
        await db.SaveChangesAsync(ct);
        return added;
    }
}
