using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Academics;
using SchoolMS.Application.Attendance;
using SchoolMS.Application.Common;
using SchoolMS.Application.Printing;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Exams;

namespace SchoolMS.Application.Exams;

/// <summary>Section results (gazette), annual results, result cards and teacher remarks.</summary>
public sealed class ResultService(
    IAppDbContextFactory dbFactory, ICurrentUser user, AccessScope scope, IExcelService excel,
    ICurrentSchool school, StoragePaths paths, IPdfRenderer pdf, IClock clock)
{
    /// <summary>Term result for a section. Pass <paramref name="termId"/> null for the annual (weighted) result.</summary>
    public async Task<SectionResult> SectionAsync(Guid? termId, Guid sessionId, Guid sectionId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Exams.Results);
        await using var db = dbFactory.Create();
        if (termId is { } tid)
            sessionId = await db.ExamTerms.AsNoTracking().Where(t => t.Id == tid).Select(t => (Guid?)t.SessionId).FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Exam term");
        await scope.EnsureSectionAsync(sessionId, sectionId, ct);
        return await LoadAsync(db, termId, sessionId, sectionId, ct);
    }

    private static async Task<SectionResult> LoadAsync(IAppDbContext db, Guid? termId, Guid sessionId, Guid sectionId, CancellationToken ct)
    {
        var section = await db.Sections.AsNoTracking().Where(s => s.Id == sectionId)
            .Select(s => new { s.ClassId, Label = s.Class!.Name + " - " + s.Name }).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Section");
        var (rules, scale) = await ExamQueries.RulesAsync(db, ct);
        ResultEngine.ClassResults results;
        string title;
        bool published;
        if (termId is { } tid)
        {
            var term = await db.ExamTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tid, ct) ?? throw new NotFoundException("Exam term");
            sessionId = term.SessionId;
            results = await ResultEngine.TermAsync(db, term, section.ClassId, rules, scale, ct);
            title = term.Name;
            published = term.IsPublished;
        }
        else
        {
            var weighted = await db.ExamTerms.AsNoTracking().Where(t => t.SessionId == sessionId && t.Weightage > 0).Select(t => t.IsPublished).ToListAsync(ct);
            if (weighted.Count == 0) throw new BusinessRuleException("No exam term has a weightage yet, so there is no annual result. Set weightages on the terms.");
            results = await ResultEngine.AnnualAsync(db, sessionId, section.ClassId, rules, scale, ct);
            title = "Annual result";
            published = weighted.All(p => p);
        }
        var sessionName = await db.AcademicSessions.Where(s => s.Id == sessionId).Select(s => s.Name).FirstAsync(ct);
        return new SectionResult(termId, title, sessionName, sectionId, section.Label, published, results.Columns,
            ResultEngine.Ordered(results.Students.Where(s => s.SectionId == sectionId)).ToList());
    }

    public async Task<byte[]> GazetteExcelAsync(Guid? termId, Guid sessionId, Guid sectionId, CancellationToken ct = default)
    {
        var r = await SectionAsync(termId, sessionId, sectionId, ct);
        var headers = new List<string> { "Position", "Roll no", "Adm. no", "Student", "Father" };
        headers.AddRange(r.Columns.Select(c => termId is null ? $"{c.Name} %" : $"{c.Name} ({c.Total:0.##})"));
        headers.AddRange(termId is null ? ["Average %", "Grade", "Result", "Class position"] : ["Obtained", "Total", "%", "Grade", "Result", "Class position"]);
        var rows = r.Students.OrderBy(s => s.SectionPosition ?? int.MaxValue).ThenBy(s => s.Name).Select(s =>
        {
            var row = new List<object?> { s.SectionPosition, s.RollNo, s.AdmissionNo, s.Name, s.FatherName };
            row.AddRange(s.Subjects.Select(x => x.IsAbsent ? "Abs" : (object?)x.Obtained));
            if (termId is not null) { row.Add(s.Obtained); row.Add(s.Total); }
            row.AddRange([s.Percent, s.Grade, s.Status.ToString(), s.ClassPosition]);
            return (IReadOnlyList<object?>)row;
        });
        return excel.Write(new ExcelSheet("Result", headers, rows, Title: $"{school.School?.Name} — {r.Title} {r.SessionName} — {r.SectionLabel}"));
    }

    public async Task<byte[]> ResultCardsPdfAsync(Guid? termId, Guid sessionId, Guid sectionId, IReadOnlyList<Guid>? studentIds = null, CancellationToken ct = default)
    {
        var r = await SectionAsync(termId, sessionId, sectionId, ct);
        await using var db = dbFactory.Create();
        var students = r.Students.Where(s => studentIds is null || studentIds.Contains(s.StudentId)).ToList();
        if (students.Count == 0) throw new BusinessRuleException("There are no results to print.");
        var ids = students.Select(s => s.StudentId).ToList();

        // Attendance for the term's period (or the whole session for the annual result).
        var term = termId is { } tid ? await db.ExamTerms.AsNoTracking().FirstAsync(t => t.Id == tid, ct) : null;
        var sid = term?.SessionId ?? sessionId;
        var session = await db.AcademicSessions.AsNoTracking().FirstAsync(s => s.Id == sid, ct);
        var from = term?.StartDate ?? session.StartDate;
        var to = term?.EndDate ?? (clock.Today < session.EndDate ? clock.Today : session.EndDate);
        var holidays = await AttendanceQueries.HolidaysAsync(db, from, to, ct);
        var attendance = (await db.StudentAttendance.AsNoTracking().Where(a => ids.Contains(a.StudentId) && a.Date >= from && a.Date <= to)
                .Select(a => new { a.StudentId, a.Date, a.Status }).ToListAsync(ct))
            .Where(a => !holidays.ContainsKey(a.Date)).GroupBy(a => a.StudentId)
            .ToDictionary(g => g.Key, g => AttendanceCounts.From(g.Select(a => a.Status)));

        var remarks = termId is { } t2
            ? await db.ResultRemarks.AsNoTracking().Where(x => x.TermId == t2 && ids.Contains(x.StudentId)).ToDictionaryAsync(x => x.StudentId, x => x.Remarks, ct)
            : [];
        var photos = await db.Students.AsNoTracking().Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.PhotoPath, ct);

        // Annual cards show each weighted term's percentage.
        var termLines = new Dictionary<Guid, List<TermLine>>();
        if (termId is null)
        {
            var terms = await db.ExamTerms.AsNoTracking().Where(t => t.SessionId == sessionId && t.Weightage > 0).OrderBy(t => t.DisplayOrder).ToListAsync(ct);
            foreach (var t in terms)
            {
                var tr = await LoadAsync(db, t.Id, sessionId, sectionId, ct);
                foreach (var s in tr.Students)
                {
                    if (!termLines.TryGetValue(s.StudentId, out var list)) termLines[s.StudentId] = list = [];
                    list.Add(new TermLine(t.Name, t.Weightage, s.Status == ResultStatus.Incomplete ? null : s.Percent, s.Status == ResultStatus.Incomplete ? null : s.Grade));
                }
            }
        }

        var cards = students.Select(s =>
        {
            var c = attendance.GetValueOrDefault(s.StudentId);
            return new ResultCard(s, r.Students.Count, c?.Percent,
                c is null ? null : $"{c.Present + c.Late} of {c.Total} days",
                remarks.GetValueOrDefault(s.StudentId) ?? s.GradeRemarks,
                PrintHelpers.ReadUpload(paths, photos.GetValueOrDefault(s.StudentId)),
                termLines.GetValueOrDefault(s.StudentId) ?? []);
        }).ToList();
        var title = termId is null ? $"Annual Result {r.SessionName}" : $"{r.Title} Examination {r.SessionName}";
        return pdf.ResultCards(new ResultCardsData(PrintHelpers.Header(school, paths), title, r.SessionName, termId is null, !r.IsPublished,
            school.School?.PrincipalName, cards));
    }

    // ---- Remarks (class teacher) ----

    public async Task<IReadOnlyList<RemarkRow>> RemarksAsync(Guid termId, Guid sectionId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Exams.EnterMarks);
        await using var db = dbFactory.Create();
        var term = await db.ExamTerms.AsNoTracking().FirstOrDefaultAsync(t => t.Id == termId, ct) ?? throw new NotFoundException("Exam term");
        await scope.EnsureSectionAsync(term.SessionId, sectionId, ct);
        var result = await LoadAsync(db, termId, term.SessionId, sectionId, ct);
        var remarks = await db.ResultRemarks.AsNoTracking().Where(r => r.TermId == termId).ToDictionaryAsync(r => r.StudentId, r => r.Remarks, ct);
        return result.Students.Select(s => new RemarkRow(s.StudentId, s.RollNo, s.Name, s.Percent, s.Grade, s.Status, remarks.GetValueOrDefault(s.StudentId))).ToList();
    }

    public async Task SaveRemarksAsync(Guid termId, Guid sectionId, IReadOnlyDictionary<Guid, string?> remarks, CancellationToken ct = default)
    {
        var rows = await RemarksAsync(termId, sectionId, ct);
        var allowed = rows.Select(r => r.StudentId).ToHashSet();
        if (remarks.Keys.Any(k => !allowed.Contains(k))) throw new BusinessRuleException("Some students are not in this section.");
        if (remarks.Values.Any(v => v?.Length > 300)) throw new BusinessRuleException("Remarks can be at most 300 characters.");
        await using var db = dbFactory.Create();
        var ids = remarks.Keys.ToList();
        var existing = await db.ResultRemarks.Where(r => r.TermId == termId && ids.Contains(r.StudentId)).ToDictionaryAsync(r => r.StudentId, ct);
        foreach (var (studentId, text) in remarks)
        {
            var clean = text.Clean();
            if (existing.TryGetValue(studentId, out var row))
            {
                if (clean is null) row.IsDeleted = true;
                else row.Remarks = clean;
            }
            else if (clean is not null)
            {
                db.ResultRemarks.Add(new ResultRemark { TermId = termId, StudentId = studentId, Remarks = clean });
            }
        }
        await db.SaveChangesAsync(ct);
    }

    // ---- Student profile ----

    public async Task<(string SessionName, IReadOnlyList<StudentTermSummary> Terms, StudentResult? Annual)> StudentSummaryAsync(Guid studentId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Exams.Results);
        await using var db = dbFactory.Create();
        var enrollment = await db.Enrollments.AsNoTracking().Where(e => e.StudentId == studentId)
            .OrderByDescending(e => e.Session!.IsActive).ThenByDescending(e => e.Session!.StartDate)
            .Select(e => new { e.SessionId, e.SectionId, SessionName = e.Session!.Name }).FirstOrDefaultAsync(ct);
        if (enrollment is null) return ("", [], null);
        var terms = await db.ExamTerms.AsNoTracking().Where(t => t.SessionId == enrollment.SessionId).OrderBy(t => t.DisplayOrder).ToListAsync(ct);
        var list = new List<StudentTermSummary>();
        foreach (var t in terms)
        {
            var r = await LoadAsync(db, t.Id, t.SessionId, enrollment.SectionId, ct);
            var mine = r.Students.FirstOrDefault(s => s.StudentId == studentId);
            list.Add(new StudentTermSummary(t.Id, t.Name, t.Weightage, t.IsPublished, mine is not null && mine.Subjects.Any(x => x.IsEntered) ? mine : null));
        }
        StudentResult? annual = null;
        if (terms.Any(t => t.Weightage > 0))
            annual = (await LoadAsync(db, null, enrollment.SessionId, enrollment.SectionId, ct)).Students.FirstOrDefault(s => s.StudentId == studentId);
        return (enrollment.SessionName, list, annual);
    }

    public static string PositionText(int? position) => position is { } p ? ResultCalculator.Ordinal(p) : "—";

    public static string PercentText(decimal? percent) => percent is { } p ? p.ToString("0.##", CultureInfo.InvariantCulture) + "%" : "—";
}
