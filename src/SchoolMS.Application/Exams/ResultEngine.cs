using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Domain.Exams;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Exams;

/// <summary>Builds term and annual results for every student in a class, with section and class positions.</summary>
internal static class ResultEngine
{
    public sealed record ClassResults(IReadOnlyList<ResultColumn> Columns, IReadOnlyList<StudentResult> Students);

    private sealed record StudentInfo(Guid StudentId, string AdmissionNo, string Name, string FatherName, string? RollNo, Guid SectionId, string SectionLabel);

    private static async Task<List<StudentInfo>> StudentsAsync(IAppDbContext db, Guid sessionId, Guid classId, CancellationToken ct) =>
        await db.Enrollments.AsNoTracking()
            .Where(e => e.SessionId == sessionId && e.Section!.ClassId == classId && e.Student!.Status != StudentStatus.Withdrawn)
            .Select(e => new StudentInfo(e.StudentId, e.Student!.AdmissionNo, e.Student.FullName, e.Student.FatherName, e.RollNo, e.SectionId,
                e.Section!.Class!.Name + " - " + e.Section.Name))
            .ToListAsync(ct);

    public static async Task<ClassResults> TermAsync(IAppDbContext db, ExamTerm term, Guid classId, ResultRules rules, IReadOnlyList<GradeBand> scale, CancellationToken ct)
    {
        var papers = await db.ExamPapers.AsNoTracking().Where(p => p.TermId == term.Id && p.ClassId == classId)
            .OrderBy(p => p.Subject!.Name).Select(p => new { p.Id, p.SubjectId, p.Subject!.Name, p.TotalMarks, p.PassingMarks }).ToListAsync(ct);
        var paperIds = papers.Select(p => p.Id).ToList();
        var marks = (await db.Marks.AsNoTracking().Where(m => paperIds.Contains(m.PaperId)).Select(m => new { m.PaperId, m.StudentId, m.Obtained, m.IsAbsent }).ToListAsync(ct))
            .ToDictionary(m => (m.PaperId, m.StudentId));
        var students = await StudentsAsync(db, term.SessionId, classId, ct);

        var results = students.Select(s =>
        {
            var subjects = papers.Select(p =>
            {
                marks.TryGetValue((p.Id, s.StudentId), out var m);
                var r = new SubjectResult(p.SubjectId, p.Name, p.TotalMarks, p.PassingMarks, m?.Obtained, m?.IsAbsent ?? false, null);
                return r with { Grade = r.Percent is { } pct ? ResultCalculator.Grade(pct, scale)?.Grade : null };
            }).ToList();
            var outcome = ResultCalculator.Evaluate(subjects.Select(x => new SubjectScore(x.Total, x.Passing, x.Obtained, x.IsAbsent)).ToList(), rules);
            return Build(s, subjects, outcome.Obtained, outcome.Total, outcome.Percent, outcome.Status, outcome.FailedSubjects, scale);
        }).ToList();
        return new ClassResults(papers.Select(p => new ResultColumn(p.SubjectId, p.Name, p.TotalMarks, p.PassingMarks)).ToList(), Rank(results));
    }

    /// <summary>
    /// Annual result: each subject's percentage is the weighted average of its term percentages, and
    /// the overall percentage is the weighted average of the term percentages. A subject passes when
    /// its weighted percentage reaches its weighted passing percentage.
    /// </summary>
    public static async Task<ClassResults> AnnualAsync(IAppDbContext db, Guid sessionId, Guid classId, ResultRules rules, IReadOnlyList<GradeBand> scale, CancellationToken ct)
    {
        var terms = await db.ExamTerms.AsNoTracking().Where(t => t.SessionId == sessionId && t.Weightage > 0).OrderBy(t => t.DisplayOrder).ToListAsync(ct);
        var termResults = new List<(ExamTerm Term, ClassResults Results)>();
        foreach (var t in terms) termResults.Add((t, await TermAsync(db, t, classId, rules, scale, ct)));
        var columns = termResults.SelectMany(t => t.Results.Columns).GroupBy(c => c.SubjectId)
            .Select(g => new ResultColumn(g.Key, g.First().Name, 100, 0)).OrderBy(c => c.Name).ToList();
        var students = await StudentsAsync(db, sessionId, classId, ct);

        var results = students.Select(s =>
        {
            var perTerm = termResults.Select(t => (t.Term, Result: t.Results.Students.FirstOrDefault(r => r.StudentId == s.StudentId))).ToList();
            var complete = perTerm.Count > 0 && perTerm.All(t => t.Result is { Status: not ResultStatus.Incomplete });
            var subjects = columns.Select(c =>
            {
                var entries = perTerm.Select(t => (t.Term.Weightage, Subject: t.Result?.Subjects.FirstOrDefault(x => x.SubjectId == c.SubjectId)))
                    .Where(x => x.Subject is not null).ToList();
                var entered = entries.Count > 0 && entries.All(x => x.Subject!.IsEntered);
                var pct = entered ? ResultCalculator.Weighted(entries.Select(x => (x.Subject!.Percent!.Value, x.Weightage))) : null;
                var passing = ResultCalculator.Weighted(entries.Select(x => (ResultCalculator.Percent(x.Subject!.Passing, x.Subject.Total), x.Weightage))) ?? 0;
                return new SubjectResult(c.SubjectId, c.Name, 100, passing, pct, false, pct is { } p ? ResultCalculator.Grade(p, scale)?.Grade : null);
            }).ToList();

            var percent = complete ? ResultCalculator.Weighted(perTerm.Select(t => (t.Result!.Percent!.Value, t.Term.Weightage))) : null;
            var failed = subjects.Count(x => x.IsEntered && !x.Passed);
            var status = percent is not { } p2 ? ResultStatus.Incomplete
                : p2 >= rules.PassPercent && !(rules.FailIfAnySubjectFails && failed > 0) ? ResultStatus.Pass : ResultStatus.Fail;
            return Build(s, subjects, subjects.Sum(x => x.Obtained ?? 0), subjects.Count * 100m, percent, status, failed, scale);
        }).ToList();
        return new ClassResults(columns, Rank(results));
    }

    private static StudentResult Build(StudentInfo s, IReadOnlyList<SubjectResult> subjects, decimal obtained, decimal total, decimal? percent,
        ResultStatus status, int failed, IReadOnlyList<GradeBand> scale)
    {
        var band = percent is { } p ? ResultCalculator.Grade(p, scale) : null;
        return new StudentResult(s.StudentId, s.AdmissionNo, s.Name, s.FatherName, s.RollNo, s.SectionId, s.SectionLabel, subjects,
            obtained, total, percent, band?.Grade, band?.Remarks, status, failed);
    }

    /// <summary>Fills section and class positions (complete results only; ties share a position).</summary>
    private static List<StudentResult> Rank(List<StudentResult> results)
    {
        decimal? Key(StudentResult r) => r.Status == ResultStatus.Incomplete ? null : r.Percent;
        var classPos = ResultCalculator.Positions(results.Select(Key).ToList());
        var ranked = results.Select((r, i) => r with { ClassPosition = classPos[i] }).ToList();
        foreach (var group in ranked.Select((r, i) => (r, i)).GroupBy(x => x.r.SectionId).ToList())
        {
            var list = group.ToList();
            var pos = ResultCalculator.Positions(list.Select(x => Key(x.r)).ToList());
            for (var k = 0; k < list.Count; k++) ranked[list[k].i] = ranked[list[k].i] with { SectionPosition = pos[k] };
        }
        return ranked;
    }

    public static IEnumerable<StudentResult> Ordered(IEnumerable<StudentResult> results) =>
        results.OrderBy(r => int.TryParse(r.RollNo, out var n) ? n : int.MaxValue).ThenBy(r => r.RollNo).ThenBy(r => r.Name);
}
