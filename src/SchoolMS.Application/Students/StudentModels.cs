using FluentValidation;
using SchoolMS.Application.Common;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Students;

public sealed record StudentFilter(
    Guid? SessionId = null,
    Guid? ClassId = null,
    Guid? SectionId = null,
    StudentStatus? Status = StudentStatus.Active,
    string? Search = null,
    Guid? FamilyId = null);

public sealed record StudentListRow(
    Guid Id, string AdmissionNo, string FullName, string FatherName, Gender Gender,
    string? ClassName, string? SectionName, Guid? SectionId, string? RollNo, string? GuardianMobile,
    StudentStatus Status, string? PhotoPath, string FamilyCode)
{
    public string ClassLabel => ClassName is null ? "—" : $"{ClassName} - {SectionName}";
}

public sealed record EnrollmentRow(Guid Id, Guid SessionId, string SessionName, Guid SectionId, string ClassName, string SectionName, string? RollNo, bool IsActiveSession);

public sealed record SiblingRow(Guid Id, string AdmissionNo, string FullName, string? ClassLabel, StudentStatus Status);

public sealed record WithdrawalRow(Guid Id, DateOnly Date, string Reason, string? Remarks, string Conduct, string SlcNo, string? LastClass, decimal OutstandingDues);

public sealed record DocumentRow(Guid Id, string Title, string FileName, string ContentType, long SizeBytes, DateTime UploadedAt);

public sealed class StudentProfile
{
    public Guid Id { get; init; }
    public required StudentEditModel Student { get; init; }
    public required GuardianModel Guardian { get; init; }
    public string FamilyCode { get; init; } = "";
    public Guid FamilyId { get; init; }
    public StudentStatus Status { get; init; }
    public string? PhotoPath { get; init; }
    public IReadOnlyList<EnrollmentRow> Enrollments { get; init; } = [];
    public IReadOnlyList<SiblingRow> Siblings { get; init; } = [];
    public WithdrawalRow? Withdrawal { get; init; }
    public EnrollmentRow? CurrentEnrollment => Enrollments.FirstOrDefault(e => e.IsActiveSession);
}

/// <summary>Editable student details.</summary>
public sealed class StudentEditModel
{
    public Guid? Id { get; set; }
    public string? AdmissionNo { get; set; }
    public DateOnly AdmissionDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string FullName { get; set; } = "";
    public string FatherName { get; set; } = "";
    public Gender Gender { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public string? BFormNo { get; set; }
    public string? Religion { get; set; } = "Islam";
    public string? Address { get; set; }
    public string? PreviousSchool { get; set; }
    public string? BloodGroup { get; set; }
}

public sealed class GuardianModel
{
    public Guid? Id { get; set; }
    public string Name { get; set; } = "";
    public string Relation { get; set; } = "Father";
    public string? Cnic { get; set; }
    public string? Mobile { get; set; }
    public string? WhatsApp { get; set; }
    public string? Occupation { get; set; }
    public string? Address { get; set; }
}

/// <summary>Everything the admission form collects.</summary>
public sealed class AdmissionModel
{
    public StudentEditModel Student { get; set; } = new();
    public GuardianModel Guardian { get; set; } = new();
    /// <summary>Set when linking to an existing family (sibling admission).</summary>
    public Guid? ExistingFamilyId { get; set; }
    public Guid SessionId { get; set; }
    public Guid SectionId { get; set; }
    public string? RollNo { get; set; }
}

public sealed record FamilyMatch(Guid FamilyId, string FamilyCode, GuardianModel Guardian, IReadOnlyList<SiblingRow> Students);

public static class StudentLists
{
    public static readonly string[] Religions = ["Islam", "Christianity", "Hinduism", "Sikhism", "Other"];
    public static readonly string[] BloodGroups = ["A+", "A-", "B+", "B-", "AB+", "AB-", "O+", "O-"];
    public static readonly string[] Relations = ["Father", "Mother", "Brother", "Sister", "Uncle", "Aunt", "Grandfather", "Grandmother", "Other"];
    public static readonly string[] WithdrawalReasons = ["Parents' request", "Shifted to another city", "Admission in another school", "Financial reasons", "Completed studies", "Long absence", "Other"];
}

public sealed class StudentEditValidator : AbstractValidator<StudentEditModel>
{
    public StudentEditValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.FatherName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.AdmissionNo).MaximumLength(30);
        RuleFor(x => x.AdmissionDate).NotEmpty();
        RuleFor(x => x.DateOfBirth)
            .Must(d => d is null || (d < DateOnly.FromDateTime(DateTime.Today) && d > DateOnly.FromDateTime(DateTime.Today).AddYears(-30)))
            .WithMessage("Date of birth looks wrong.");
        RuleFor(x => x.BFormNo).Matches(Validation.CnicPattern).When(x => !string.IsNullOrWhiteSpace(x.BFormNo))
            .WithMessage("B-Form no. must look like 35202-1234567-1.");
        RuleFor(x => x.BloodGroup).Must(b => b is null || StudentLists.BloodGroups.Contains(b)).WithMessage("Unknown blood group.");
    }
}

public sealed class GuardianValidator : AbstractValidator<GuardianModel>
{
    public GuardianValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Relation).NotEmpty().MaximumLength(30);
        RuleFor(x => x.Cnic).Matches(Validation.CnicPattern).When(x => !string.IsNullOrWhiteSpace(x.Cnic))
            .WithMessage("CNIC must look like 35202-1234567-1.");
        RuleFor(x => x.Mobile).NotEmpty().WithMessage("Guardian mobile is required (used for SMS).")
            .Matches(Validation.MobilePattern).WithMessage("Mobile must look like 0300-1234567.");
        RuleFor(x => x.WhatsApp).Matches(Validation.MobilePattern).When(x => !string.IsNullOrWhiteSpace(x.WhatsApp))
            .WithMessage("WhatsApp no. must look like 0300-1234567.");
    }
}

public sealed class AdmissionValidator : AbstractValidator<AdmissionModel>
{
    public AdmissionValidator()
    {
        RuleFor(x => x.Student).SetValidator(new StudentEditValidator());
        RuleFor(x => x.Guardian).SetValidator(new GuardianValidator());
        RuleFor(x => x.SessionId).NotEmpty().WithMessage("There is no active session. Create one under School setup → Sessions.");
        RuleFor(x => x.SectionId).NotEmpty().WithMessage("Select a class and section.");
        RuleFor(x => x.RollNo).MaximumLength(10);
    }
}
