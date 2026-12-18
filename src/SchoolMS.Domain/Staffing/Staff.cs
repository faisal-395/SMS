using SchoolMS.Domain.Common;

namespace SchoolMS.Domain.Staffing;

public enum StaffStatus
{
    Active = 0,
    OnLeave = 1,
    Resigned = 2,
    Terminated = 3,
}

public class Staff : BaseEntity
{
    public string EmployeeNo { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? FatherName { get; set; }
    public string? Cnic { get; set; }
    public string? Mobile { get; set; }
    public string? Address { get; set; }
    public string Designation { get; set; } = "Teacher";
    public string? Qualification { get; set; }
    public DateOnly JoinDate { get; set; }
    public decimal BasicSalary { get; set; }
    public StaffStatus Status { get; set; } = StaffStatus.Active;
    public bool IsTeacher { get; set; } = true;
    /// <summary>Optional login for this person (teachers).</summary>
    public Guid? UserId { get; set; }
}
