using SchoolMS.Application.Abstractions;

namespace SchoolMS.Application.Printing;

/// <summary>School details printed at the top of every document.</summary>
public sealed record SchoolHeader(string Name, string? Address, string? Phone, string? Email, string? RegistrationNo, string? PrincipalName, byte[]? Logo);

public sealed record SlcData(
    SchoolHeader School, string SlcNo, string AdmissionNo, string StudentName, string FatherName, string Gender,
    DateOnly? DateOfBirth, string? BFormNo, DateOnly AdmissionDate, string? AdmissionClass, DateOnly WithdrawalDate,
    string? LastClass, string Reason, string Conduct, string? Remarks, bool DuesCleared, DateOnly IssuedOn);

public sealed record AdmissionFormData(
    SchoolHeader School, string AdmissionNo, DateOnly AdmissionDate, string FullName, string FatherName, string Gender,
    DateOnly? DateOfBirth, string? BFormNo, string? Religion, string? BloodGroup, string? Address, string? PreviousSchool,
    string? ClassLabel, string? RollNo, string SessionName, string FamilyCode,
    string GuardianName, string GuardianRelation, string? GuardianCnic, string? GuardianMobile, string? GuardianWhatsApp, string? GuardianOccupation,
    byte[]? Photo);

public sealed record IdCardData(string AdmissionNo, string FullName, string FatherName, string? ClassLabel, string? RollNo,
    string? GuardianMobile, string? BloodGroup, DateOnly? DateOfBirth, byte[]? Photo);

public sealed record IdCardsData(SchoolHeader School, string SessionName, DateOnly ValidUntil, IReadOnlyList<IdCardData> Cards);

/// <summary>Renders QuestPDF documents (Infrastructure/Pdf). One method per document type.</summary>
public partial interface IPdfRenderer
{
    byte[] SchoolLeavingCertificate(SlcData data);
    byte[] AdmissionForm(AdmissionFormData data);
    byte[] IdCards(IdCardsData data);
}

public static class PrintHelpers
{
    public static SchoolHeader Header(ICurrentSchool school, StoragePaths paths)
    {
        var s = school.School ?? throw new InvalidOperationException("School is not configured.");
        return new SchoolHeader(s.Name, s.Address, s.Phone, s.Email, s.RegistrationNo, s.PrincipalName, ReadUpload(paths, s.LogoPath));
    }

    public static byte[]? ReadUpload(StoragePaths paths, string? relative)
    {
        var file = paths.ResolveUpload(relative);
        return file is not null && File.Exists(file) ? File.ReadAllBytes(file) : null;
    }
}
