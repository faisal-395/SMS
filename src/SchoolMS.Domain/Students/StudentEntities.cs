using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Common;

namespace SchoolMS.Domain.Students;

public enum Gender
{
    Male = 0,
    Female = 1,
}

public enum StudentStatus
{
    Active = 0,
    Withdrawn = 1,
    Graduated = 2,
}

/// <summary>Siblings who share a guardian. Used for sibling discounts and family vouchers.</summary>
public class Family : BaseEntity
{
    /// <summary>e.g. FAM-0042</summary>
    public string Code { get; set; } = "";
    public List<Guardian> Guardians { get; set; } = [];
    public List<Student> Students { get; set; } = [];
}

public class Guardian : BaseEntity
{
    public Guid FamilyId { get; set; }
    public Family? Family { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Father, Mother, Uncle, Grandfather, …</summary>
    public string Relation { get; set; } = "Father";
    public string? Cnic { get; set; }
    /// <summary>Normalised 03001234567. Used for SMS.</summary>
    public string? Mobile { get; set; }
    public string? WhatsApp { get; set; }
    public string? Occupation { get; set; }
    public string? Address { get; set; }
}

public class Student : BaseEntity, IAuditable
{
    public string AdmissionNo { get; set; } = "";
    public DateOnly AdmissionDate { get; set; }
    public string FullName { get; set; } = "";
    public string FatherName { get; set; } = "";
    public Gender Gender { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public string? BFormNo { get; set; }
    public string? Religion { get; set; }
    /// <summary>Relative path under the uploads folder.</summary>
    public string? PhotoPath { get; set; }
    public string? Address { get; set; }
    public string? PreviousSchool { get; set; }
    public string? BloodGroup { get; set; }
    public StudentStatus Status { get; set; } = StudentStatus.Active;

    public Guid FamilyId { get; set; }
    public Family? Family { get; set; }
    public Guid GuardianId { get; set; }
    public Guardian? Guardian { get; set; }

    public List<Enrollment> Enrollments { get; set; } = [];
}

/// <summary>A student's place in a section for one session. One per student per session.</summary>
public class Enrollment : BaseEntity, IAuditable
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid SessionId { get; set; }
    public AcademicSession? Session { get; set; }
    public Guid SectionId { get; set; }
    public Section? Section { get; set; }
    public string? RollNo { get; set; }
}

public class StudentDocument : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public string Title { get; set; } = "";
    public string FileName { get; set; } = "";
    public string StoredPath { get; set; } = "";
    public string ContentType { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }
}

public class Withdrawal : BaseEntity, IAuditable
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public DateOnly WithdrawalDate { get; set; }
    public string Reason { get; set; } = "";
    public string? Remarks { get; set; }
    public string Conduct { get; set; } = "Good";
    /// <summary>School Leaving Certificate number, e.g. SLC-0007.</summary>
    public string SlcNo { get; set; } = "";
    /// <summary>Class/section at the time of leaving (snapshot for the certificate).</summary>
    public string? LastClass { get; set; }
    public decimal OutstandingDues { get; set; }
}
