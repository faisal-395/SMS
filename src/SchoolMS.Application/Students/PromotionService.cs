using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Students;

public enum PromotionDecision
{
    Promote,
    Detain,
    Graduate,
    Skip,
}

public sealed class PromotionCandidate
{
    public Guid StudentId { get; init; }
    public string AdmissionNo { get; init; } = "";
    public string FullName { get; init; } = "";
    public string? RollNo { get; init; }
    /// <summary>From exam results when available, otherwise null.</summary>
    public bool? Passed { get; init; }
    /// <summary>Already enrolled in the target session (will be skipped).</summary>
    public bool AlreadyEnrolled { get; init; }
    public PromotionDecision Decision { get; set; }
}

public sealed record PromotionPlan(
    Guid SourceSessionId, Guid SourceSectionId, string SourceClassName, bool IsFinalClass,
    Guid? SuggestedTargetClassId, IReadOnlyList<PromotionCandidate> Candidates);

public sealed record PromotionRequest(
    Guid SourceSessionId, Guid SourceSectionId, Guid TargetSessionId, Guid? TargetSectionId,
    IReadOnlyList<(Guid StudentId, PromotionDecision Decision)> Decisions);

public sealed record PromotionResult(int Promoted, int Detained, int Graduated, int Skipped);

public sealed class PromotionService(IAppDbContextFactory dbFactory, ICurrentUser user, IPromotionResultProvider results)
{
    public async Task<PromotionPlan> PlanAsync(Guid sourceSessionId, Guid sourceSectionId, Guid targetSessionId, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var section = await db.Sections.AsNoTracking().Include(s => s.Class).FirstOrDefaultAsync(s => s.Id == sourceSectionId, ct)
                      ?? throw new NotFoundException("Section");
        var nextClassId = await db.Classes.Where(c => c.DisplayOrder > section.Class!.DisplayOrder)
            .OrderBy(c => c.DisplayOrder).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);
        var passMap = await results.GetResultsAsync(sourceSessionId, sourceSectionId, ct);
        var inTarget = (await db.Enrollments.Where(e => e.SessionId == targetSessionId).Select(e => e.StudentId).ToListAsync(ct)).ToHashSet();

        var rows = await db.Enrollments.AsNoTracking()
            .Where(e => e.SessionId == sourceSessionId && e.SectionId == sourceSectionId && e.Student!.Status == StudentStatus.Active)
            .Select(e => new { e.StudentId, e.Student!.AdmissionNo, e.Student.FullName, e.RollNo })
            .ToListAsync(ct);

        var candidates = rows
            .OrderBy(r => int.TryParse(r.RollNo, out var n) ? n : int.MaxValue).ThenBy(r => r.FullName)
            .Select(r =>
            {
                bool? passed = passMap.TryGetValue(r.StudentId, out var p) ? p : null;
                var already = inTarget.Contains(r.StudentId);
                return new PromotionCandidate
                {
                    StudentId = r.StudentId, AdmissionNo = r.AdmissionNo, FullName = r.FullName, RollNo = r.RollNo,
                    Passed = passed, AlreadyEnrolled = already,
                    Decision = already ? PromotionDecision.Skip
                        : passed == false ? PromotionDecision.Detain
                        : nextClassId is null ? PromotionDecision.Graduate
                        : PromotionDecision.Promote,
                };
            }).ToList();

        return new PromotionPlan(sourceSessionId, sourceSectionId, section.Class!.Name, nextClassId is null, nextClassId, candidates);
    }

    public async Task<PromotionResult> PromoteAsync(PromotionRequest request, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.Promote);
        if (request.SourceSessionId == request.TargetSessionId)
            throw new BusinessRuleException("Choose a different target session (normally next year's).");

        await using var db = dbFactory.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var sourceSection = await db.Sections.Include(s => s.Class).FirstOrDefaultAsync(s => s.Id == request.SourceSectionId, ct)
                            ?? throw new NotFoundException("Section");

        if (request.Decisions.Any(d => d.Decision == PromotionDecision.Promote) && request.TargetSectionId is null)
            throw new BusinessRuleException("Select the target class and section for promoted students.");

        // Detained students stay in the same class: same section name if it exists, else the first section.
        var sameClassSections = await db.Sections.Where(s => s.ClassId == sourceSection.ClassId).OrderBy(s => s.Name).ToListAsync(ct);
        var detainSectionId = (sameClassSections.FirstOrDefault(s => s.Name == sourceSection.Name) ?? sameClassSections.First()).Id;

        var studentIds = request.Decisions.Select(d => d.StudentId).ToList();
        var sourceEnrollments = await db.Enrollments.Where(e => e.SessionId == request.SourceSessionId && studentIds.Contains(e.StudentId))
            .ToDictionaryAsync(e => e.StudentId, ct);
        var alreadyInTarget = (await db.Enrollments.Where(e => e.SessionId == request.TargetSessionId && studentIds.Contains(e.StudentId))
            .Select(e => e.StudentId).ToListAsync(ct)).ToHashSet();
        var students = await db.Students.Where(s => studentIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);

        var usedRolls = new Dictionary<Guid, HashSet<string>>();
        async Task<HashSet<string>> RollsAsync(Guid sectionId)
        {
            if (!usedRolls.TryGetValue(sectionId, out var set))
            {
                set = (await db.Enrollments.Where(e => e.SessionId == request.TargetSessionId && e.SectionId == sectionId && e.RollNo != null)
                    .Select(e => e.RollNo!).ToListAsync(ct)).ToHashSet();
                usedRolls[sectionId] = set;
            }
            return set;
        }

        int promoted = 0, detained = 0, graduated = 0, skipped = 0;
        foreach (var (studentId, decision) in request.Decisions.OrderBy(d => sourceEnrollments.TryGetValue(d.StudentId, out var e) && int.TryParse(e.RollNo, out var n) ? n : int.MaxValue))
        {
            if (decision == PromotionDecision.Skip || alreadyInTarget.Contains(studentId) || !students.TryGetValue(studentId, out var student)
                || student.Status != StudentStatus.Active)
            {
                skipped++;
                continue;
            }

            if (decision == PromotionDecision.Graduate)
            {
                student.Status = StudentStatus.Graduated;
                graduated++;
                continue;
            }

            var targetSectionId = decision == PromotionDecision.Detain ? detainSectionId : request.TargetSectionId!.Value;
            var rolls = await RollsAsync(targetSectionId);
            var roll = sourceEnrollments.TryGetValue(studentId, out var src) ? src.RollNo : null;
            if (roll is null || rolls.Contains(roll))
            {
                var next = rolls.Select(r => int.TryParse(r, out var n) ? n : 0).DefaultIfEmpty(0).Max() + 1;
                roll = next.ToString();
            }
            rolls.Add(roll);
            db.Enrollments.Add(new Enrollment { StudentId = studentId, SessionId = request.TargetSessionId, SectionId = targetSectionId, RollNo = roll });
            if (decision == PromotionDecision.Detain) detained++; else promoted++;
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new PromotionResult(promoted, detained, graduated, skipped);
    }
}
