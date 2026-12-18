using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Academics;

namespace SchoolMS.Application.Academics;

public sealed record SessionRow(Guid Id, string Name, DateOnly StartDate, DateOnly EndDate, bool IsActive);

public sealed class SessionModel
{
    public Guid? Id { get; set; }
    public string Name { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public bool IsActive { get; set; }
}

public sealed class SessionValidator : AbstractValidator<SessionModel>
{
    public SessionValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(50);
        RuleFor(x => x.StartDate).NotEmpty();
        RuleFor(x => x.EndDate).GreaterThan(x => x.StartDate).WithMessage("End date must be after the start date.");
    }
}

public sealed class SessionService(IAppDbContextFactory dbFactory, ICurrentUser user, IValidator<SessionModel> validator)
{
    public async Task<IReadOnlyList<SessionRow>> ListAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.AcademicSessions.AsNoTracking().OrderByDescending(s => s.StartDate)
            .Select(s => new SessionRow(s.Id, s.Name, s.StartDate, s.EndDate, s.IsActive)).ToListAsync(ct);
    }

    public async Task<SessionRow?> GetActiveAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.AcademicSessions.AsNoTracking().Where(s => s.IsActive)
            .Select(s => new SessionRow(s.Id, s.Name, s.StartDate, s.EndDate, s.IsActive)).FirstOrDefaultAsync(ct);
    }

    /// <summary>Suggests the next session after the latest one, e.g. 2026-27 → 2027-28.</summary>
    public async Task<SessionModel> SuggestNextAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var last = await db.AcademicSessions.AsNoTracking().OrderByDescending(s => s.StartDate).FirstOrDefaultAsync(ct);
        var start = last is null ? new DateOnly(DateTime.Today.Month >= 4 ? DateTime.Today.Year : DateTime.Today.Year - 1, 4, 1) : last.EndDate.AddDays(1);
        var end = start.AddYears(1).AddDays(-1);
        return new SessionModel { Name = $"{start.Year}-{(start.Year + 1) % 100:00}", StartDate = start, EndDate = end, IsActive = last is null };
    }

    public async Task<Guid> SaveAsync(SessionModel model, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await validator.ValidateAndThrowAsync(model, ct);
        await using var db = dbFactory.Create();
        var name = model.Name.Trim();
        if (await db.AcademicSessions.AnyAsync(s => s.Name == name && s.Id != model.Id, ct))
            throw new BusinessRuleException($"A session named '{name}' already exists.");
        if (await db.AcademicSessions.AnyAsync(s => s.Id != model.Id && s.StartDate <= model.EndDate && model.StartDate <= s.EndDate, ct))
            throw new BusinessRuleException("These dates overlap another session.");

        AcademicSession session;
        if (model.Id is { } id)
        {
            session = await db.AcademicSessions.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw new NotFoundException("Session");
        }
        else
        {
            session = new AcademicSession();
            db.AcademicSessions.Add(session);
        }
        session.Name = name;
        session.StartDate = model.StartDate;
        session.EndDate = model.EndDate;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (model.IsActive && !session.IsActive)
        {
            await DeactivateOthersAsync(db, session.Id, ct);
        }
        // An edit cannot deactivate the only active session; use "Set active" on another one.
        session.IsActive = model.IsActive || session.IsActive;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return session.Id;
    }

    public async Task SetActiveAsync(Guid id, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await using var db = dbFactory.Create();
        var session = await db.AcademicSessions.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw new NotFoundException("Session");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await DeactivateOthersAsync(db, id, ct);
        session.IsActive = true;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await using var db = dbFactory.Create();
        var session = await db.AcademicSessions.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw new NotFoundException("Session");
        if (session.IsActive) throw new BusinessRuleException("The active session cannot be deleted.");
        if (await SessionUsage.IsUsedAsync(db, id, ct))
            throw new BusinessRuleException("This session already has data (enrollments, assignments or fees) and cannot be deleted.");
        db.AcademicSessions.Remove(session);
        await db.SaveChangesAsync(ct);
    }

    private static async Task DeactivateOthersAsync(IAppDbContext db, Guid keepId, CancellationToken ct)
    {
        var others = await db.AcademicSessions.Where(s => s.IsActive && s.Id != keepId).ToListAsync(ct);
        foreach (var o in others) o.IsActive = false;
        // Save first so the "one active session" unique index never sees two active rows.
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Checks whether a session is referenced. Extended as modules are added.</summary>
internal static partial class SessionUsage
{
    public static async Task<bool> IsUsedAsync(IAppDbContext db, Guid sessionId, CancellationToken ct)
    {
        if (await db.TeacherAssignments.AnyAsync(t => t.SessionId == sessionId, ct)) return true;
        var checks = new List<Func<Task<bool>>>();
        AddChecks(db, sessionId, ct, checks);
        foreach (var check in checks) if (await check()) return true;
        return false;
    }

    static partial void AddChecks(IAppDbContext db, Guid sessionId, CancellationToken ct, List<Func<Task<bool>>> checks);
}
