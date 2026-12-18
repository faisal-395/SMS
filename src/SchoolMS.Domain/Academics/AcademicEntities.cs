using SchoolMS.Domain.Common;
using SchoolMS.Domain.Staffing;

namespace SchoolMS.Domain.Academics;

/// <summary>An academic year, e.g. "2026-27". Exactly one session is active at a time.</summary>
public class AcademicSession : BaseEntity
{
    public string Name { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public bool IsActive { get; set; }
}

/// <summary>A class / grade (Playgroup, Nursery, 1 … 10). Named SchoolClass to avoid clashing with "class".</summary>
public class SchoolClass : BaseEntity
{
    public string Name { get; set; } = "";
    /// <summary>Promotion order: students move from a class to the next DisplayOrder.</summary>
    public int DisplayOrder { get; set; }
    public List<Section> Sections { get; set; } = [];
    public List<ClassSubject> Subjects { get; set; } = [];
}

public class Section : BaseEntity
{
    public Guid ClassId { get; set; }
    public SchoolClass? Class { get; set; }
    public string Name { get; set; } = "";
    public int Capacity { get; set; } = 40;
    public Guid? ClassTeacherId { get; set; }
    public Staff? ClassTeacher { get; set; }
}

public class Subject : BaseEntity
{
    public string Name { get; set; } = "";
    public string? Code { get; set; }
}

/// <summary>Which subjects are taught in which class.</summary>
public class ClassSubject : BaseEntity
{
    public Guid ClassId { get; set; }
    public SchoolClass? Class { get; set; }
    public Guid SubjectId { get; set; }
    public Subject? Subject { get; set; }
}

/// <summary>Teacher ↔ section ↔ subject, per session.</summary>
public class TeacherAssignment : BaseEntity
{
    public Guid SessionId { get; set; }
    public AcademicSession? Session { get; set; }
    public Guid SectionId { get; set; }
    public Section? Section { get; set; }
    public Guid SubjectId { get; set; }
    public Subject? Subject { get; set; }
    public Guid StaffId { get; set; }
    public Staff? Staff { get; set; }
}
