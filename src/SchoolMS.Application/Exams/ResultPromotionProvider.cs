using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Students;
using Microsoft.EntityFrameworkCore;

namespace SchoolMS.Application.Exams;

/// <summary>
/// Feeds pass/fail into the promotion wizard: the annual (weighted) result when terms have
/// weightages, otherwise the last published term. Students without a complete result are left out.
/// </summary>
public sealed class ResultPromotionProvider(IAppDbContextFactory dbFactory) : IPromotionResultProvider
{
    public async Task<IReadOnlyDictionary<Guid, bool>> GetResultsAsync(Guid sessionId, Guid sectionId, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var classId = await db.Sections.Where(s => s.Id == sectionId).Select(s => (Guid?)s.ClassId).FirstOrDefaultAsync(ct);
        if (classId is null) throw new NotFoundException("Section");
        var (rules, scale) = await ExamQueries.RulesAsync(db, ct);

        ResultEngine.ClassResults results;
        if (await db.ExamTerms.AnyAsync(t => t.SessionId == sessionId && t.Weightage > 0, ct))
        {
            results = await ResultEngine.AnnualAsync(db, sessionId, classId.Value, rules, scale, ct);
        }
        else
        {
            var last = await db.ExamTerms.AsNoTracking().Where(t => t.SessionId == sessionId && t.IsPublished)
                .OrderByDescending(t => t.DisplayOrder).FirstOrDefaultAsync(ct);
            if (last is null) return new Dictionary<Guid, bool>();
            results = await ResultEngine.TermAsync(db, last, classId.Value, rules, scale, ct);
        }
        return results.Students.Where(s => s.SectionId == sectionId && s.Status != ResultStatus.Incomplete)
            .ToDictionary(s => s.StudentId, s => s.Status == ResultStatus.Pass);
    }
}
