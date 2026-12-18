using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Academics;

namespace SchoolMS.Application.Academics;

public sealed record SubjectRow(Guid Id, string Name, string? Code, int ClassCount);

public sealed class SubjectModel
{
    public Guid? Id { get; set; }
    public string Name { get; set; } = "";
    public string? Code { get; set; }
}

public sealed class SubjectValidator : AbstractValidator<SubjectModel>
{
    public SubjectValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Code).MaximumLength(20);
    }
}

public sealed class SubjectService(IAppDbContextFactory dbFactory, ICurrentUser user, IValidator<SubjectModel> validator)
{
    public static readonly (string Name, string Code)[] CommonSubjects =
    [
        ("English", "ENG"), ("Urdu", "URD"), ("Mathematics", "MTH"), ("General Science", "SCI"), ("Islamiat", "ISL"),
        ("Social Studies", "SST"), ("Computer Science", "CS"), ("Nazra Quran", "NQ"), ("General Knowledge", "GK"),
        ("Drawing", "DRW"), ("Pakistan Studies", "PST"), ("Physics", "PHY"), ("Chemistry", "CHE"), ("Biology", "BIO"),
    ];

    public async Task<IReadOnlyList<SubjectRow>> ListAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.Subjects.AsNoTracking().OrderBy(s => s.Name)
            .Select(s => new SubjectRow(s.Id, s.Name, s.Code, db.ClassSubjects.Count(cs => cs.SubjectId == s.Id)))
            .ToListAsync(ct);
    }

    public async Task<Guid> SaveAsync(SubjectModel model, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await validator.ValidateAndThrowAsync(model, ct);
        await using var db = dbFactory.Create();
        var name = model.Name.Trim();
        if (await db.Subjects.AnyAsync(s => s.Name == name && s.Id != model.Id, ct))
            throw new BusinessRuleException($"A subject named '{name}' already exists.");
        Subject entity;
        if (model.Id is { } id)
        {
            entity = await db.Subjects.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw new NotFoundException("Subject");
        }
        else
        {
            entity = new Subject();
            db.Subjects.Add(entity);
        }
        entity.Name = name;
        entity.Code = model.Code.Clean()?.ToUpperInvariant();
        await db.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task<int> AddCommonSubjectsAsync(CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await using var db = dbFactory.Create();
        var existing = (await db.Subjects.Select(s => s.Name).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var added = 0;
        foreach (var (name, code) in CommonSubjects.Where(s => !existing.Contains(s.Name)))
        {
            db.Subjects.Add(new Subject { Name = name, Code = code });
            added++;
        }
        await db.SaveChangesAsync(ct);
        return added;
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await using var db = dbFactory.Create();
        var entity = await db.Subjects.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw new NotFoundException("Subject");
        if (await SubjectUsage.IsUsedAsync(db, id, ct))
            throw new BusinessRuleException("This subject is assigned to teachers or has marks and cannot be deleted. Remove it from classes instead.");
        db.ClassSubjects.RemoveRange(await db.ClassSubjects.Where(x => x.SubjectId == id).ToListAsync(ct));
        db.Subjects.Remove(entity);
        await db.SaveChangesAsync(ct);
    }
}

internal static partial class SubjectUsage
{
    public static async Task<bool> IsUsedAsync(IAppDbContext db, Guid subjectId, CancellationToken ct)
    {
        if (await db.TeacherAssignments.AnyAsync(t => t.SubjectId == subjectId, ct)) return true;
        var checks = new List<Func<Task<bool>>>();
        AddChecks(db, subjectId, ct, checks);
        foreach (var check in checks) if (await check()) return true;
        return false;
    }

    static partial void AddChecks(IAppDbContext db, Guid subjectId, CancellationToken ct, List<Func<Task<bool>>> checks);
}
