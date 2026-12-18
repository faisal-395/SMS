using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Domain.Exams;

namespace SchoolMS.Application.Exams;

internal static class ExamQueries
{
    public static async Task<(ResultRules Rules, IReadOnlyList<GradeBand> Scale)> RulesAsync(IAppDbContext db, CancellationToken ct)
    {
        var s = await db.ExamSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new ExamSettings();
        var scale = await db.GradeScales.AsNoTracking().OrderByDescending(g => g.MinPercent)
            .Select(g => new GradeBand(g.Grade, g.MinPercent, g.Remarks)).ToListAsync(ct);
        return (new ResultRules(s.PassPercent, s.FailIfAnySubjectFails), scale.Count > 0 ? scale : ResultCalculator.DefaultScale);
    }
}
