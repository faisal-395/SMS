using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Academics;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Exams;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Exams;

/// <summary>Marks entry by term, section and subject. Teachers only see their own subjects.</summary>
public sealed class MarksService(IAppDbContextFactory dbFactory, ICurrentUser user, AccessScope scope)
{
    /// <summary>Sections the user may enter marks for in a session. Null = all.</summary>
    public Task<HashSet<Guid>?> AllowedSectionsAsync(Guid sessionId, CancellationToken ct = default) => scope.AllowedSectionIdsAsync(sessionId, ct);

    public async Task<IReadOnlyList<MarksSubject>> SubjectsAsync(Guid termId, Guid sectionId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Exams.EnterMarks);
        await using var db = dbFactory.Create();
        var term = await db.ExamTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == termId, ct) ?? throw new NotFoundException("Exam term");
        await scope.EnsureSectionAsync(term.SessionId, sectionId, ct);
        var allowed = await scope.AllowedSubjectIdsAsync(term.SessionId, sectionId, ct);
        var classId = await db.Sections.Where(s => s.Id == sectionId).Select(s => s.ClassId).FirstAsync(ct);
        var students = Students(db, term.SessionId, sectionId);
        var count = await students.CountAsync(ct);
        var papers = await db.ExamPapers.AsNoTracking().Where(p => p.TermId == termId && p.ClassId == classId)
            .OrderBy(p => p.Subject!.Name)
            .Select(p => new MarksSubject(p.SubjectId, p.Subject!.Name, p.Id, p.TotalMarks,
                db.Marks.Count(m => m.PaperId == p.Id && students.Any(e => e.StudentId == m.StudentId)), count))
            .ToListAsync(ct);
        return allowed is null ? papers : papers.Where(p => allowed.Contains(p.SubjectId)).ToList();
    }

    public async Task<MarksSheet> SheetAsync(Guid termId, Guid sectionId, Guid subjectId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Exams.EnterMarks);
        await using var db = dbFactory.Create();
        var term = await db.ExamTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == termId, ct) ?? throw new NotFoundException("Exam term");
        await scope.EnsureSectionAsync(term.SessionId, sectionId, ct);
        await scope.EnsureSubjectAsync(term.SessionId, sectionId, subjectId, ct);
        var section = await db.Sections.AsNoTracking().Where(s => s.Id == sectionId)
            .Select(s => new { s.ClassId, Label = s.Class!.Name + " - " + s.Name }).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Section");
        var paper = await db.ExamPapers.AsNoTracking().Include(p => p.Subject)
            .FirstOrDefaultAsync(p => p.TermId == termId && p.ClassId == section.ClassId && p.SubjectId == subjectId, ct)
            ?? throw new BusinessRuleException("There is no paper for this subject in this term. Ask the admin to set up the papers first.");

        var marks = await db.Marks.AsNoTracking().Where(m => m.PaperId == paper.Id).ToDictionaryAsync(m => m.StudentId, ct);
        var rows = await Students(db, term.SessionId, sectionId)
            .Select(e => new { e.StudentId, e.RollNo, e.Student!.AdmissionNo, e.Student.FullName }).ToListAsync(ct);
        return new MarksSheet(term.Id, term.Name, sectionId, section.Label, subjectId, paper.Subject!.Name, paper.Id, paper.TotalMarks, paper.PassingMarks,
            term.IsPublished,
            rows.OrderBy(r => int.TryParse(r.RollNo, out var n) ? n : int.MaxValue).ThenBy(r => r.RollNo).ThenBy(r => r.FullName)
                .Select(r => marks.TryGetValue(r.StudentId, out var m)
                    ? new MarkRow(r.StudentId, r.RollNo, r.AdmissionNo, r.FullName, m.Obtained, m.IsAbsent, true)
                    : new MarkRow(r.StudentId, r.RollNo, r.AdmissionNo, r.FullName, null, false, false))
                .ToList());
    }

    /// <summary>Saves a section's marks for a paper. A blank, not-absent entry removes an earlier mark.</summary>
    public async Task<int> SaveAsync(SaveMarksRequest r, CancellationToken ct = default)
    {
        user.Demand(Permissions.Exams.EnterMarks);
        await using var db = dbFactory.Create();
        var paper = await db.ExamPapers.AsNoTracking().Include(p => p.Term).FirstOrDefaultAsync(p => p.Id == r.PaperId, ct) ?? throw new NotFoundException("Exam paper");
        var sheet = await SheetAsync(paper.TermId, r.SectionId, paper.SubjectId, ct);
        if (sheet.PaperId != paper.Id) throw new BusinessRuleException("This paper is not for this section's class.");
        if (sheet.IsLocked) throw new BusinessRuleException("Results for this term are published, so marks are read-only.");

        var allowed = sheet.Rows.Select(x => x.StudentId).ToHashSet();
        foreach (var e in r.Entries)
        {
            if (!allowed.Contains(e.StudentId)) throw new BusinessRuleException("Some students are not in this section.");
            if (e.IsAbsent) continue;
            if (e.Obtained is { } o && (o < 0 || o > paper.TotalMarks))
            {
                var name = sheet.Rows.First(x => x.StudentId == e.StudentId).Name;
                throw new BusinessRuleException($"{name}: marks must be between 0 and {paper.TotalMarks:0.##}.");
            }
            if (e.Obtained is { } v && decimal.Round(v, 2) != v) throw new BusinessRuleException("Marks can have at most two decimal places.");
        }

        var ids = r.Entries.Select(e => e.StudentId).ToList();
        var existing = await db.Marks.Where(m => m.PaperId == paper.Id && ids.Contains(m.StudentId)).ToDictionaryAsync(m => m.StudentId, ct);
        var saved = 0;
        foreach (var e in r.Entries)
        {
            var blank = !e.IsAbsent && e.Obtained is null;
            if (existing.TryGetValue(e.StudentId, out var mark))
            {
                if (blank) { mark.IsDeleted = true; continue; }
                if (mark.IsAbsent == e.IsAbsent && mark.Obtained == (e.IsAbsent ? null : e.Obtained)) { saved++; continue; }
                mark.IsAbsent = e.IsAbsent;
                mark.Obtained = e.IsAbsent ? null : e.Obtained;
                saved++;
            }
            else if (!blank)
            {
                db.Marks.Add(new Mark { PaperId = paper.Id, StudentId = e.StudentId, IsAbsent = e.IsAbsent, Obtained = e.IsAbsent ? null : e.Obtained });
                saved++;
            }
        }
        await db.SaveChangesAsync(ct);
        return saved;
    }

    internal static IQueryable<Domain.Students.Enrollment> Students(IAppDbContext db, Guid sessionId, Guid sectionId) =>
        db.Enrollments.Where(e => e.SessionId == sessionId && e.SectionId == sectionId && e.Student!.Status == StudentStatus.Active);
}
