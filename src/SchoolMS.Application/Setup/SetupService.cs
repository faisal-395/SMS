using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Schools;

namespace SchoolMS.Application.Setup;

public sealed class SetupRequest
{
    public string SchoolName { get; set; } = "";
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? PrincipalName { get; set; }
    public string? RegistrationNo { get; set; }

    public string AdminFullName { get; set; } = "";
    public string AdminUserName { get; set; } = "admin";
    public string? AdminEmail { get; set; }
    public string AdminPassword { get; set; } = "";
    public string ConfirmPassword { get; set; } = "";
}

public sealed class SetupRequestValidator : AbstractValidator<SetupRequest>
{
    public SetupRequestValidator()
    {
        RuleFor(x => x.SchoolName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Phone).MaximumLength(50);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.AdminFullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.AdminUserName).NotEmpty().MaximumLength(50).Matches("^[a-zA-Z0-9._-]+$")
            .WithMessage("User name may only contain letters, digits, dot, dash and underscore.");
        RuleFor(x => x.AdminEmail).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.AdminEmail));
        RuleFor(x => x.AdminPassword).NotEmpty().MinimumLength(8).WithMessage(Resources.Strings.PasswordTooShort);
        RuleFor(x => x.ConfirmPassword).Equal(x => x.AdminPassword).WithMessage(Resources.Strings.PasswordsDoNotMatch);
    }
}

/// <summary>First-run setup: creates the single School row and the first Admin user.</summary>
public sealed class SetupService(
    IAppDbContextFactory dbFactory,
    IIdentityService identity,
    ICurrentSchool currentSchool,
    IValidator<SetupRequest> validator)
{
    public async Task<bool> IsSetupRequiredAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        // System code: the school filter is not set up yet, so look past it explicitly.
        var hasSchool = await db.Schools.IgnoreQueryFilters().AnyAsync(s => !s.IsDeleted, ct);
        return !hasSchool || !await identity.AnyUsersAsync(ct);
    }

    public async Task CompleteSetupAsync(SetupRequest request, CancellationToken ct = default)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        if (!await IsSetupRequiredAsync(ct)) throw new BusinessRuleException(Resources.Strings.SetupAlreadyDone);

        School? school;
        await using (var db = dbFactory.Create())
        {
            // A previous attempt may have saved the school but failed creating the admin.
            school = await db.Schools.IgnoreQueryFilters().FirstOrDefaultAsync(s => !s.IsDeleted, ct);
        }
        school ??= new School();
        var isNew = school.CreatedAt == default;
        school.Name = request.SchoolName.Trim();
        school.Address = request.Address?.Trim();
        school.Phone = request.Phone?.Trim();
        school.Email = request.Email?.Trim();
        school.PrincipalName = request.PrincipalName?.Trim();
        school.RegistrationNo = request.RegistrationNo?.Trim();
        school.SchoolId = school.Id;

        await using (var db = dbFactory.Create())
        {
            if (isNew) db.Schools.Add(school); else db.Schools.Update(school);
            await db.SaveChangesAsync(ct);
        }

        await identity.EnsureRolesAsync(ct);
        await identity.CreateUserAsync(school.Id, request.AdminUserName.Trim(), request.AdminFullName.Trim(),
            request.AdminEmail?.Trim(), request.AdminPassword, [Roles.Admin], null, ct);

        await currentSchool.RefreshAsync(ct);
    }
}
