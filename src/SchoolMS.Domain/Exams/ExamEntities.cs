using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Common;
using SchoolMS.Domain.Students;

namespace SchoolMS.Domain.Exams;

/// <summary>An exam term in a session (First Term, Mid Term, Final…).</summary>
public class ExamTerm : BaseEntity
{
    public Guid SessionId { get; set; }
    public AcademicSession? Session { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Share of the annual result, in percent (0 = not part of the annual result).</summary>
    public decimal Weightage { get; set; }
    public int DisplayOrder { get; set; }
    /// <summary>Optional period used for the attendance % printed on result cards.</summary>
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    /// <summary>Once published, marks are read-only and results can be printed.</summary>
    public bool IsPublished { get; set; }
    public DateTime? PublishedAt { get; set; }
    public string? PublishedBy { get; set; }
    public List<ExamPaper> Papers { get; set; } = [];
}

/// <summary>One subject's exam for a class in a term.</summary>
public class ExamPaper : BaseEntity
{
    public Guid TermId { get; set; }
    public ExamTerm? Term { get; set; }
    public Guid ClassId { get; set; }
    public SchoolClass? Class { get; set; }
    public Guid SubjectId { get; set; }
    public Subject? Subject { get; set; }
    public decimal TotalMarks { get; set; }
    public decimal PassingMarks { get; set; }
    public DateOnly? Date { get; set; }
}

/// <summary>Marks obtained by a student in a paper. Absent students have no obtained marks.</summary>
public class Mark : BaseEntity, IAuditable
{
    public Guid PaperId { get; set; }
    public ExamPaper? Paper { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public decimal? Obtained { get; set; }
    public bool IsAbsent { get; set; }
}

/// <summary>One band of the grade scale, e.g. A+ from 90%.</summary>
public class GradeScale : BaseEntity
{
    public string Grade { get; set; } = "";
    public decimal MinPercent { get; set; }
    public string? Remarks { get; set; }
}

public class ExamSettings : BaseEntity
{
    /// <summary>Overall percentage needed to pass.</summary>
    public decimal PassPercent { get; set; } = 50;
    /// <summary>Fail the whole result when any subject is below its passing marks.</summary>
    public bool FailIfAnySubjectFails { get; set; } = true;
}

/// <summary>Class teacher's remarks for a student's result card in a term.</summary>
public class ResultRemark : BaseEntity
{
    public Guid TermId { get; set; }
    public ExamTerm? Term { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public string Remarks { get; set; } = "";
}
