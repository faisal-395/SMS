using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Academics;

namespace SchoolMS.Application.Academics;

public sealed record SectionRow(Guid Id, Guid ClassId, string Name, int Capacity, Guid? ClassTeacherId, string? ClassTeacherName);

public sealed record ClassRow(Guid Id, string Name, int DisplayOrder, IReadOnlyList<SectionRow> Sections, int SubjectCount);

public sealed class ClassModel
{
    public Guid? Id { get; set; }
    public string Name { get; set; } = "";
}

public sealed class SectionModel
{
    public Guid? Id { get; set; }
    public Guid ClassId { get; set; }
    public string Name { get; set; } = "A";
    public int Capacity { get; set; } = 40;
    public Guid? ClassTeacherId { get; set; }
}

public sealed class ClassValidator : AbstractValidator<ClassModel>
{
    public ClassValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(50);
}

public sealed class SectionValidator : AbstractValidator<SectionModel>
{
    public SectionValidator()
    {
        RuleFor(x => x.ClassId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Capacity).InclusiveBetween(1, 500);
    }
}

public sealed class ClassService(
    IAppDbContextFactory dbFactory,
    ICurrentUser user,
    IValidator<ClassModel> classValidator,
    IValidator<SectionModel> sectionValidator)
{
    public static readonly string[] StandardClasses =
        ["Playgroup", "Nursery", "Prep", "Class 1", "Class 2", "Class 3", "Class 4", "Class 5", "Class 6", "Class 7", "Class 8", "Class 9", "Class 10"];

    public async Task<IReadOnlyList<ClassRow>> ListAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var classes = await db.Classes.AsNoTracking().OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name)
            .Select(c => new
            {
                c.Id, c.Name, c.DisplayOrder,
                Sections = c.Sections.Where(s => !s.IsDeleted).OrderBy(s => s.Name)
                    .Select(s => new SectionRow(s.Id, s.ClassId, s.Name, s.Capacity, s.ClassTeacherId, s.ClassTeacher != null ? s.ClassTeacher.FullName : null))
                    .ToList(),
                SubjectCount = c.Subjects.Count(x => !x.IsDeleted),
            })
            .ToListAsync(ct);
        return classes.Select(c => new ClassRow(c.Id, c.Name, c.DisplayOrder, c.Sections, c.SubjectCount)).ToList();
    }

    public async Task<Guid> SaveClassAsync(ClassModel model, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await classValidator.ValidateAndThrowAsync(model, ct);
        await using var db = dbFactory.Create();
        var name = model.Name.Trim();
        if (await db.Classes.AnyAsync(c => c.Name == name && c.Id != model.Id, ct))
            throw new BusinessRuleException($"A class named '{name}' already exists.");

        SchoolClass entity;
        if (model.Id is { } id)
        {
            entity = await db.Classes.FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw new NotFoundException("Class");
        }
        else
        {
            var maxOrder = await db.Classes.MaxAsync(c => (int?)c.DisplayOrder, ct) ?? 0;
            entity = new SchoolClass { DisplayOrder = maxOrder + 1 };
            db.Classes.Add(entity);
        }
        entity.Name = name;
        await db.SaveChangesAsync(ct);
        return entity.Id;
    }

    /// <summary>Adds Playgroup → Class 10 (skipping names that exist), each with section A.</summary>
    public async Task<int> AddStandardClassesAsync(CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await using var db = dbFactory.Create();
        var existing = (await db.Classes.Select(c => c.Name).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var order = await db.Classes.MaxAsync(c => (int?)c.DisplayOrder, ct) ?? 0;
        var added = 0;
        foreach (var name in StandardClasses.Where(n => !existing.Contains(n)))
        {
            var c = new SchoolClass { Name = name, DisplayOrder = ++order };
            c.Sections.Add(new Section { Name = "A", Capacity = 40 });
            db.Classes.Add(c);
            added++;
        }
        await db.SaveChangesAsync(ct);
        return added;
    }

    /// <summary>Swaps display (promotion) order with the neighbouring class.</summary>
    public async Task MoveAsync(Guid classId, bool up, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await using var db = dbFactory.Create();
        var classes = await db.Classes.OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name).ToListAsync(ct);
        var index = classes.FindIndex(c => c.Id == classId);
        var other = up ? index - 1 : index + 1;
        if (index < 0 || other < 0 || other >= classes.Count) return;
        (classes[index], classes[other]) = (classes[other], classes[index]);
        for (var i = 0; i < classes.Count; i++) classes[i].DisplayOrder = i + 1;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteClassAsync(Guid classId, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await using var db = dbFactory.Create();
        var entity = await db.Classes.FirstOrDefaultAsync(c => c.Id == classId, ct) ?? throw new NotFoundException("Class");
        if (await db.Sections.AnyAsync(s => s.ClassId == classId, ct))
            throw new BusinessRuleException("Delete the class's sections first.");
        var mappings = await db.ClassSubjects.Where(x => x.ClassId == classId).ToListAsync(ct);
        db.ClassSubjects.RemoveRange(mappings);
        db.Classes.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> SaveSectionAsync(SectionModel model, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await sectionValidator.ValidateAndThrowAsync(model, ct);
        await using var db = dbFactory.Create();
        var name = model.Name.Trim().ToUpperInvariant();
        if (!await db.Classes.AnyAsync(c => c.Id == model.ClassId, ct)) throw new NotFoundException("Class");
        if (await db.Sections.AnyAsync(s => s.ClassId == model.ClassId && s.Name == name && s.Id != model.Id, ct))
            throw new BusinessRuleException($"Section '{name}' already exists in this class.");

        Section entity;
        if (model.Id is { } id)
        {
            entity = await db.Sections.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw new NotFoundException("Section");
        }
        else
        {
            entity = new Section { ClassId = model.ClassId };
            db.Sections.Add(entity);
        }
        entity.Name = name;
        entity.Capacity = model.Capacity;
        entity.ClassTeacherId = model.ClassTeacherId;
        await db.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task DeleteSectionAsync(Guid sectionId, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await using var db = dbFactory.Create();
        var entity = await db.Sections.FirstOrDefaultAsync(s => s.Id == sectionId, ct) ?? throw new NotFoundException("Section");
        if (await SectionUsage.IsUsedAsync(db, sectionId, ct))
            throw new BusinessRuleException("This section has students or teacher assignments and cannot be deleted.");
        db.Sections.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> GetSubjectIdsAsync(Guid classId, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.ClassSubjects.Where(x => x.ClassId == classId).Select(x => x.SubjectId).ToListAsync(ct);
    }

    public async Task SetSubjectsAsync(Guid classId, IEnumerable<Guid> subjectIds, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await using var db = dbFactory.Create();
        var wanted = subjectIds.ToHashSet();
        var current = await db.ClassSubjects.Where(x => x.ClassId == classId).ToListAsync(ct);
        db.ClassSubjects.RemoveRange(current.Where(c => !wanted.Contains(c.SubjectId)));
        var have = current.Select(c => c.SubjectId).ToHashSet();
        foreach (var id in wanted.Where(id => !have.Contains(id)))
            db.ClassSubjects.Add(new ClassSubject { ClassId = classId, SubjectId = id });
        await db.SaveChangesAsync(ct);
    }
}

internal static partial class SectionUsage
{
    public static async Task<bool> IsUsedAsync(IAppDbContext db, Guid sectionId, CancellationToken ct)
    {
        if (await db.TeacherAssignments.AnyAsync(t => t.SectionId == sectionId, ct)) return true;
        var checks = new List<Func<Task<bool>>>();
        AddChecks(db, sectionId, ct, checks);
        foreach (var check in checks) if (await check()) return true;
        return false;
    }

    static partial void AddChecks(IAppDbContext db, Guid sectionId, CancellationToken ct, List<Func<Task<bool>>> checks);
}
