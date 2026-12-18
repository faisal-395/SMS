using FluentValidation;

namespace SchoolMS.Application.Exams;

public sealed class ExamTermModel
{
    public Guid? Id { get; set; }
    public Guid SessionId { get; set; }
    public string Name { get; set; } = "";
    public decimal Weightage { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
}

public sealed class ExamTermValidator : AbstractValidator<ExamTermModel>
{
    public ExamTermValidator()
    {
        RuleFor(x => x.SessionId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(60);
        RuleFor(x => x.Weightage).InclusiveBetween(0, 100);
        RuleFor(x => x.EndDate).GreaterThanOrEqualTo(x => x.StartDate).When(x => x.StartDate is not null && x.EndDate is not null)
            .WithMessage("'To' must be on or after 'From'.");
    }
}

public sealed record ExamTermRow(
    Guid Id, Guid SessionId, string Name, decimal Weightage, int DisplayOrder, DateOnly? StartDate, DateOnly? EndDate,
    bool IsPublished, DateTime? PublishedAt, string? PublishedBy, int Papers, int MarksEntered);

public sealed record PaperRow(Guid SubjectId, string SubjectName, Guid? PaperId, decimal? TotalMarks, decimal? PassingMarks, DateOnly? Date, int Marks);

public sealed class PaperInput
{
    public Guid SubjectId { get; set; }
    public string SubjectName { get; set; } = "";
    public bool Included { get; set; }
    public decimal TotalMarks { get; set; } = 100;
    public decimal PassingMarks { get; set; } = 50;
    public DateOnly? Date { get; set; }
    public int Marks { get; set; }
}

public sealed class GradeBandModel
{
    public string Grade { get; set; } = "";
    public decimal MinPercent { get; set; }
    public string? Remarks { get; set; }
}

public sealed class ExamSettingsModel
{
    public decimal PassPercent { get; set; } = 50;
    public bool FailIfAnySubjectFails { get; set; } = true;
    public List<GradeBandModel> Scale { get; set; } = [];
}

public sealed class ExamSettingsValidator : AbstractValidator<ExamSettingsModel>
{
    public ExamSettingsValidator()
    {
        RuleFor(x => x.PassPercent).InclusiveBetween(0, 100);
        RuleFor(x => x.Scale).NotEmpty().WithMessage("Add at least one grade.");
        RuleForEach(x => x.Scale).ChildRules(b =>
        {
            b.RuleFor(g => g.Grade).NotEmpty().MaximumLength(5);
            b.RuleFor(g => g.MinPercent).InclusiveBetween(0, 100);
            b.RuleFor(g => g.Remarks).MaximumLength(60);
        });
        RuleFor(x => x.Scale).Must(s => s.Select(g => g.MinPercent).Distinct().Count() == s.Count)
            .WithMessage("Two grades cannot start at the same percentage.");
        RuleFor(x => x.Scale).Must(s => s.Count == 0 || s.Min(g => g.MinPercent) == 0)
            .WithMessage("The lowest grade must start at 0% so every result gets a grade.");
    }
}

// ---- Marks ----

public sealed record MarkRow(Guid StudentId, string? RollNo, string AdmissionNo, string Name, decimal? Obtained, bool IsAbsent, bool IsSaved);

public sealed record MarksSheet(
    Guid TermId, string TermName, Guid SectionId, string SectionLabel, Guid SubjectId, string SubjectName,
    Guid PaperId, decimal TotalMarks, decimal PassingMarks, bool IsLocked, IReadOnlyList<MarkRow> Rows);

public sealed record MarkEntry(Guid StudentId, decimal? Obtained, bool IsAbsent);

public sealed record SaveMarksRequest(Guid PaperId, Guid SectionId, IReadOnlyList<MarkEntry> Entries);

public sealed record MarksSubject(Guid SubjectId, string SubjectName, Guid PaperId, decimal TotalMarks, int Entered, int Students);

// ---- Results ----

public sealed record SubjectResult(Guid SubjectId, string SubjectName, decimal Total, decimal Passing, decimal? Obtained, bool IsAbsent, string? Grade)
{
    public bool IsEntered => IsAbsent || Obtained is not null;
    public bool Passed => IsEntered && !IsAbsent && (Obtained ?? 0) >= Passing;
    public decimal? Percent => IsEntered ? ResultCalculator.Percent(IsAbsent ? 0 : Obtained ?? 0, Total) : null;
}

public sealed record StudentResult(
    Guid StudentId, string AdmissionNo, string Name, string FatherName, string? RollNo, Guid SectionId, string SectionLabel,
    IReadOnlyList<SubjectResult> Subjects, decimal Obtained, decimal Total, decimal? Percent, string? Grade, string? GradeRemarks,
    ResultStatus Status, int FailedSubjects, int? SectionPosition = null, int? ClassPosition = null);

public sealed record ResultColumn(Guid SubjectId, string Name, decimal Total, decimal Passing);

public sealed record SectionResult(
    Guid? TermId, string Title, string SessionName, Guid SectionId, string SectionLabel, bool IsPublished,
    IReadOnlyList<ResultColumn> Columns, IReadOnlyList<StudentResult> Students)
{
    public int Passed => Students.Count(s => s.Status == ResultStatus.Pass);
    public int Failed => Students.Count(s => s.Status == ResultStatus.Fail);
    public int Incomplete => Students.Count(s => s.Status == ResultStatus.Incomplete);
    public decimal? Average => Students.Where(s => s.Percent is not null).Select(s => s.Percent!.Value).DefaultIfEmpty().Average() is var a
        && Students.Any(s => s.Percent is not null) ? Math.Round(a, 2) : null;
}

/// <summary>A student's result in one term, for the profile tab.</summary>
public sealed record StudentTermSummary(Guid TermId, string TermName, decimal Weightage, bool IsPublished, StudentResult? Result);

public sealed record RemarkRow(Guid StudentId, string? RollNo, string Name, decimal? Percent, string? Grade, ResultStatus Status, string? Remarks);
