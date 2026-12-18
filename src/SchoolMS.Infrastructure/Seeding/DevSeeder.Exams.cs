using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolMS.Application.Abstractions;
using SchoolMS.Domain.Exams;
using SchoolMS.Domain.Students;
using SchoolMS.Infrastructure.Persistence;

namespace SchoolMS.Infrastructure.Seeding;

public static partial class DevSeeder
{
    /// <summary>
    /// First, Mid and Final terms. First term is fully marked and published; Mid term is marked but not published
    /// (a few papers still missing); Final term only has its papers.
    /// </summary>
    private static async Task SeedExamsAsync(IServiceProvider sp, SeedContext ctx, CancellationToken ct)
    {
        var factory = ActivatorUtilities.CreateInstance<AppDbContextFactory>(sp, new SeedUser("principal"));
        var clock = sp.GetRequiredService<IClock>();
        await using var db = factory.CreateDbContext();

        db.ExamSettings.Add(new ExamSettings { PassPercent = 50, FailIfAnySubjectFails = true });
        foreach (var b in Application.Exams.ResultCalculator.DefaultScale)
            db.GradeScales.Add(new GradeScale { Grade = b.Grade, MinPercent = b.MinPercent, Remarks = b.Remarks });

        var first = new ExamTerm { SessionId = ctx.ActiveSessionId, Name = "First Term", Weightage = 20, DisplayOrder = 1,
            StartDate = new(2026, 4, 1), EndDate = new(2026, 9, 30), IsPublished = true, PublishedAt = new DateTime(2026, 10, 5, 6, 0, 0, DateTimeKind.Utc), PublishedBy = "principal" };
        var mid = new ExamTerm { SessionId = ctx.ActiveSessionId, Name = "Mid Term", Weightage = 30, DisplayOrder = 2, StartDate = new(2026, 10, 1), EndDate = new(2026, 12, 20) };
        var final = new ExamTerm { SessionId = ctx.ActiveSessionId, Name = "Final Term", Weightage = 50, DisplayOrder = 3, StartDate = new(2027, 1, 1), EndDate = new(2027, 3, 15) };
        db.ExamTerms.AddRange(first, mid, final);

        var classSubjects = await db.ClassSubjects.AsNoTracking().Select(cs => new { cs.ClassId, cs.SubjectId, cs.Class!.DisplayOrder }).ToListAsync(ct);
        var papers = new Dictionary<(Guid Term, Guid Class), List<ExamPaper>>();
        foreach (var term in new[] { first, mid, final })
        {
            var start = term.Name == "First Term" ? new DateOnly(2026, 9, 14) : term.Name == "Mid Term" ? new DateOnly(2026, 12, 7) : new DateOnly(2027, 3, 1);
            foreach (var g in classSubjects.GroupBy(c => c.ClassId))
            {
                var day = 0;
                var list = new List<ExamPaper>();
                foreach (var cs in g)
                {
                    // Early years (Playgroup–Prep) take 50-mark papers.
                    var total = cs.DisplayOrder <= 2 ? 50m : 100m;
                    var date = start.AddDays(day++);
                    if (date.DayOfWeek == DayOfWeek.Sunday) date = date.AddDays(1);
                    list.Add(new ExamPaper { Term = term, ClassId = cs.ClassId, SubjectId = cs.SubjectId, TotalMarks = total, PassingMarks = total / 2, Date = date });
                }
                db.ExamPapers.AddRange(list);
                papers[(term.Id, g.Key)] = list;
            }
        }
        await db.SaveChangesAsync(ct);

        var students = await db.Enrollments.AsNoTracking()
            .Where(e => e.SessionId == ctx.ActiveSessionId && e.Student!.Status == StudentStatus.Active)
            .Select(e => new { e.StudentId, e.SectionId, e.Section!.ClassId, e.Student!.AdmissionDate }).ToListAsync(ct);

        // Each student has a stable "ability" so results look consistent across terms; a few struggle.
        var ability = students.ToDictionary(s => s.StudentId, _ => 0.62 + Rng.NextDouble() * 0.33);
        var weak = students.OrderBy(s => s.StudentId).Where((_, i) => i % 9 == 4).Select(s => s.StudentId).ToHashSet();
        foreach (var id in weak) ability[id] = 0.42 + Rng.NextDouble() * 0.12;
        // Mid term: one section has not entered its last subject yet.
        var pendingSection = students.Select(s => s.SectionId).Distinct().OrderBy(x => x).Skip(2).First();

        foreach (var term in new[] { first, mid })
        {
            foreach (var s in students)
            {
                if (s.AdmissionDate > (term.EndDate ?? clock.Today)) continue;
                if (!papers.TryGetValue((term.Id, s.ClassId), out var list)) continue;
                foreach (var (p, i) in list.Select((p, i) => (p, i)))
                {
                    if (term == mid && s.SectionId == pendingSection && i == list.Count - 1) continue;
                    if (Rng.Next(60) == 0)
                    {
                        db.Marks.Add(new Mark { PaperId = p.Id, StudentId = s.StudentId, IsAbsent = true });
                        continue;
                    }
                    var pct = Math.Clamp(ability[s.StudentId] + (Rng.NextDouble() - 0.5) * 0.16, 0.1, 1.0);
                    var obtained = Math.Round((decimal)pct * p.TotalMarks * 2, MidpointRounding.AwayFromZero) / 2; // half marks
                    db.Marks.Add(new Mark { PaperId = p.Id, StudentId = s.StudentId, Obtained = obtained });
                }
            }
        }

        string[] remarks = ["Excellent performance, keep it up.", "Hardworking and well-behaved.", "Good progress this term.", "Can do better with more practice.", "Should read more at home."];
        foreach (var s in students.Where((_, i) => i % 3 == 0))
            db.ResultRemarks.Add(new ResultRemark { TermId = first.Id, StudentId = s.StudentId, Remarks = remarks[Rng.Next(remarks.Length)] });
        await db.SaveChangesAsync(ct);
    }
}
