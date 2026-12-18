using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Exams;

namespace SchoolMS.Application.Exams;

/// <summary>Exam terms, papers, grade scale, result rules and publishing.</summary>
public sealed class ExamSetupService(
    IAppDbContextFactory dbFactory, ICurrentUser user, IClock clock,
    IValidator<ExamTermModel> termValidator, IValidator<ExamSettingsModel> settingsValidator)
{
    public static readonly (string Name, decimal Weight)[] StandardTerms = [("First Term", 20), ("Mid Term", 30), ("Final Term", 50)];

    // ---- Terms ----

    public async Task<IReadOnlyList<ExamTermRow>> TermsAsync(Guid sessionId, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.ExamTerms.AsNoTracking().Where(t => t.SessionId == sessionId).OrderBy(t => t.DisplayOrder).ThenBy(t => t.Name)
            .Select(t => new ExamTermRow(t.Id, t.SessionId, t.Name, t.Weightage, t.DisplayOrder, t.StartDate, t.EndDate,
                t.IsPublished, t.PublishedAt, t.PublishedBy, t.Papers.Count(p => !p.IsDeleted),
                db.Marks.Count(m => m.Paper!.TermId == t.Id)))
            .ToListAsync(ct);
    }

    public async Task<Guid> SaveTermAsync(ExamTermModel m, CancellationToken ct = default)
    {
        user.Demand(Permissions.Exams.Setup);
        await termValidator.ValidateAndThrowAsync(m, ct);
        await using var db = dbFactory.Create();
        var name = m.Name.Trim();
        if (await db.ExamTerms.AnyAsync(t => t.SessionId == m.SessionId && t.Id != m.Id && t.Name.ToLower() == name.ToLower(), ct))
            throw new BusinessRuleException($"This session already has a term called '{name}'.");
        var otherWeight = await db.ExamTerms.Where(t => t.SessionId == m.SessionId && t.Id != m.Id).SumAsync(t => t.Weightage, ct);
        if (otherWeight + m.Weightage > 100)
            throw new BusinessRuleException($"Weightages add up to {otherWeight + m.Weightage:0.##}%. They can total at most 100%.");

        var term = m.Id is { } id
            ? await db.ExamTerms.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("Exam term")
            : db.ExamTerms.Add(new ExamTerm
            {
                SessionId = m.SessionId,
                DisplayOrder = (await db.ExamTerms.Where(t => t.SessionId == m.SessionId).MaxAsync(t => (int?)t.DisplayOrder, ct) ?? 0) + 1,
            }).Entity;
        term.Name = name;
        term.Weightage = m.Weightage;
        term.StartDate = m.StartDate;
        term.EndDate = m.EndDate;
        await db.SaveChangesAsync(ct);
        return term.Id;
    }

    public async Task DeleteTermAsync(Guid id, CancellationToken ct = default)
    {
        user.Demand(Permissions.Exams.Setup);
        await using var db = dbFactory.Create();
        var term = await db.ExamTerms.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("Exam term");
        if (await db.Marks.AnyAsync(m => m.Paper!.TermId == id, ct)) throw new BusinessRuleException("Marks have been entered for this term, so it cannot be deleted.");
        foreach (var p in await db.ExamPapers.Where(p => p.TermId == id).ToListAsync(ct)) p.IsDeleted = true;
        term.IsDeleted = true;
        await db.SaveChangesAsync(ct);
    }

    public async Task SetPublishedAsync(Guid termId, bool published, CancellationToken ct = default)
    {
        user.Demand(Permissions.Exams.Publish);
        await using var db = dbFactory.Create();
        var term = await db.ExamTerms.FirstOrDefaultAsync(t => t.Id == termId, ct) ?? throw new NotFoundException("Exam term");
        term.IsPublished = published;
        term.PublishedAt = published ? clock.UtcNow : null;
        term.PublishedBy = published ? user.UserName : null;
        await db.SaveChangesAsync(ct);
    }

    // ---- Papers ----

    /// <summary>Every subject taught in the class, with its paper in the term if one exists.</summary>
    public async Task<IReadOnlyList<PaperRow>> PapersAsync(Guid termId, Guid classId, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var papers = await db.ExamPapers.AsNoTracking().Where(p => p.TermId == termId && p.ClassId == classId)
            .Select(p => new { p.Id, p.SubjectId, SubjectName = p.Subject!.Name, p.TotalMarks, p.PassingMarks, p.Date, Marks = db.Marks.Count(m => m.PaperId == p.Id) })
            .ToListAsync(ct);
        var subjects = await db.ClassSubjects.AsNoTracking().Where(cs => cs.ClassId == classId)
            .Select(cs => new { cs.SubjectId, cs.Subject!.Name }).ToListAsync(ct);
        var rows = subjects.Select(s => papers.FirstOrDefault(p => p.SubjectId == s.SubjectId) is { } p
                ? new PaperRow(s.SubjectId, s.Name, p.Id, p.TotalMarks, p.PassingMarks, p.Date, p.Marks)
                : new PaperRow(s.SubjectId, s.Name, null, null, null, null, 0))
            .Concat(papers.Where(p => subjects.All(s => s.SubjectId != p.SubjectId))
                .Select(p => new PaperRow(p.SubjectId, p.SubjectName, p.Id, p.TotalMarks, p.PassingMarks, p.Date, p.Marks)));
        return rows.OrderBy(r => r.SubjectName).ToList();
    }

    public async Task SavePapersAsync(Guid termId, Guid classId, IReadOnlyList<PaperInput> inputs, CancellationToken ct = default)
    {
        user.Demand(Permissions.Exams.Setup);
        foreach (var i in inputs.Where(i => i.Included))
        {
            if (i.TotalMarks <= 0 || i.TotalMarks > 1000) throw new BusinessRuleException($"{i.SubjectName}: total marks must be between 1 and 1000.");
            if (i.PassingMarks < 0 || i.PassingMarks > i.TotalMarks) throw new BusinessRuleException($"{i.SubjectName}: passing marks must be between 0 and the total.");
        }
        await using var db = dbFactory.Create();
        var term = await db.ExamTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == termId, ct) ?? throw new NotFoundException("Exam term");
        if (term.IsPublished) throw new BusinessRuleException("Results for this term are published. Unpublish them to change papers.");
        var existing = await db.ExamPapers.Where(p => p.TermId == termId && p.ClassId == classId).ToListAsync(ct);
        foreach (var i in inputs)
        {
            var paper = existing.FirstOrDefault(p => p.SubjectId == i.SubjectId);
            if (!i.Included)
            {
                if (paper is null) continue;
                if (await db.Marks.AnyAsync(m => m.PaperId == paper.Id, ct))
                    throw new BusinessRuleException($"{i.SubjectName}: marks have been entered, so the paper cannot be removed.");
                paper.IsDeleted = true;
                continue;
            }
            if (paper is null)
            {
                paper = db.ExamPapers.Add(new ExamPaper { TermId = termId, ClassId = classId, SubjectId = i.SubjectId }).Entity;
            }
            else if (paper.TotalMarks != i.TotalMarks
                && await db.Marks.AnyAsync(m => m.PaperId == paper.Id && m.Obtained > i.TotalMarks, ct))
            {
                throw new BusinessRuleException($"{i.SubjectName}: some students already have more than {i.TotalMarks:0.##} marks.");
            }
            paper.TotalMarks = i.TotalMarks;
            paper.PassingMarks = i.PassingMarks;
            paper.Date = i.Date;
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Copies the paper setup of one class to other classes in the same term (subjects they teach only).</summary>
    public async Task<int> CopyPapersAsync(Guid termId, Guid fromClassId, IReadOnlyList<Guid> toClassIds, CancellationToken ct = default)
    {
        user.Demand(Permissions.Exams.Setup);
        var source = await PapersAsync(termId, fromClassId, ct);
        var count = 0;
        foreach (var classId in toClassIds.Where(c => c != fromClassId))
        {
            var target = await PapersAsync(termId, classId, ct);
            var inputs = target.Select(t => source.FirstOrDefault(s => s.SubjectId == t.SubjectId && s.PaperId is not null) is { } s
                ? new PaperInput { SubjectId = t.SubjectId, SubjectName = t.SubjectName, Included = true, TotalMarks = s.TotalMarks!.Value, PassingMarks = s.PassingMarks!.Value, Date = s.Date }
                : new PaperInput { SubjectId = t.SubjectId, SubjectName = t.SubjectName, Included = t.PaperId is not null, TotalMarks = t.TotalMarks ?? 100, PassingMarks = t.PassingMarks ?? 50, Date = t.Date })
                .ToList();
            await SavePapersAsync(termId, classId, inputs, ct);
            count++;
        }
        return count;
    }

    // ---- Settings ----

    public async Task<ExamSettingsModel> GetSettingsAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var (rules, scale) = await ExamQueries.RulesAsync(db, ct);
        return new ExamSettingsModel
        {
            PassPercent = rules.PassPercent, FailIfAnySubjectFails = rules.FailIfAnySubjectFails,
            Scale = scale.Select(b => new GradeBandModel { Grade = b.Grade, MinPercent = b.MinPercent, Remarks = b.Remarks }).ToList(),
        };
    }

    public async Task SaveSettingsAsync(ExamSettingsModel m, CancellationToken ct = default)
    {
        user.Demand(Permissions.Exams.Setup);
        await settingsValidator.ValidateAndThrowAsync(m, ct);
        await using var db = dbFactory.Create();
        var s = await db.ExamSettings.FirstOrDefaultAsync(ct) ?? db.ExamSettings.Add(new ExamSettings()).Entity;
        s.PassPercent = m.PassPercent;
        s.FailIfAnySubjectFails = m.FailIfAnySubjectFails;
        foreach (var old in await db.GradeScales.ToListAsync(ct)) old.IsDeleted = true;
        foreach (var b in m.Scale.OrderByDescending(b => b.MinPercent))
            db.GradeScales.Add(new GradeScale { Grade = b.Grade.Trim(), MinPercent = b.MinPercent, Remarks = b.Remarks.Clean() });
        await db.SaveChangesAsync(ct);
    }
}
