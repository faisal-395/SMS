using SchoolMS.Domain.Common;

namespace SchoolMS.Domain.Schools;

/// <summary>The school profile. For a School row, SchoolId == Id.</summary>
public class School : BaseEntity
{
    public string Name { get; set; } = "";
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? PrincipalName { get; set; }
    public string? RegistrationNo { get; set; }
    /// <summary>Path relative to the uploads folder, e.g. "logo/abc.png".</summary>
    public string? LogoPath { get; set; }
    /// <summary>Prefix for auto-generated admission numbers, e.g. "ADM-".</summary>
    public string AdmissionNoPrefix { get; set; } = "ADM-";
    public int NextAdmissionNo { get; set; } = 1;
}
