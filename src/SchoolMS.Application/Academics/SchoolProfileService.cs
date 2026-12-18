using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;

namespace SchoolMS.Application.Academics;

public sealed class SchoolProfileModel
{
    public string Name { get; set; } = "";
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? PrincipalName { get; set; }
    public string? RegistrationNo { get; set; }
    public string AdmissionNoPrefix { get; set; } = "ADM-";
    public string? LogoPath { get; set; }
}

public sealed class SchoolProfileValidator : AbstractValidator<SchoolProfileModel>
{
    public SchoolProfileValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Phone).MaximumLength(50);
        RuleFor(x => x.AdmissionNoPrefix).MaximumLength(20).Matches("^[A-Za-z0-9/_-]*$")
            .WithMessage("Prefix may contain letters, digits, '-', '/' and '_' only.");
    }
}

public sealed class SchoolProfileService(
    IAppDbContextFactory dbFactory,
    ICurrentSchool currentSchool,
    ICurrentUser user,
    StoragePaths paths,
    IValidator<SchoolProfileModel> validator)
{
    public const long MaxLogoBytes = 2 * 1024 * 1024;
    private static readonly string[] LogoExtensions = [".png", ".jpg", ".jpeg"];

    public async Task<SchoolProfileModel> GetAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var s = await db.Schools.AsNoTracking().SingleAsync(ct);
        return new SchoolProfileModel
        {
            Name = s.Name, Address = s.Address, Phone = s.Phone, Email = s.Email,
            PrincipalName = s.PrincipalName, RegistrationNo = s.RegistrationNo,
            AdmissionNoPrefix = s.AdmissionNoPrefix, LogoPath = s.LogoPath,
        };
    }

    public async Task SaveAsync(SchoolProfileModel model, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await validator.ValidateAndThrowAsync(model, ct);
        await using (var db = dbFactory.Create())
        {
            var s = await db.Schools.SingleAsync(ct);
            s.Name = model.Name.Trim();
            s.Address = model.Address.Clean();
            s.Phone = model.Phone.Clean();
            s.Email = model.Email.Clean();
            s.PrincipalName = model.PrincipalName.Clean();
            s.RegistrationNo = model.RegistrationNo.Clean();
            s.AdmissionNoPrefix = model.AdmissionNoPrefix.Trim();
            await db.SaveChangesAsync(ct);
        }
        await currentSchool.RefreshAsync(ct);
    }

    /// <summary>Stores the logo under data/uploads/logo and returns its relative path.</summary>
    public async Task<string> SaveLogoAsync(Stream content, string fileName, CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (!LogoExtensions.Contains(ext)) throw new BusinessRuleException("The logo must be a PNG or JPG image.");

        var relative = Path.Combine("logo", $"{Guid.CreateVersion7():N}{ext}");
        var full = paths.ResolveUpload(relative)!;
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await using (var file = File.Create(full))
        {
            await content.CopyToAsync(file, ct);
            if (file.Length > MaxLogoBytes)
            {
                file.Close();
                File.Delete(full);
                throw new BusinessRuleException("The logo must be smaller than 2 MB.");
            }
        }

        string? old;
        await using (var db = dbFactory.Create())
        {
            var s = await db.Schools.SingleAsync(ct);
            old = s.LogoPath;
            s.LogoPath = relative.Replace('\\', '/');
            await db.SaveChangesAsync(ct);
        }
        if (paths.ResolveUpload(old) is { } oldFile && File.Exists(oldFile)) File.Delete(oldFile);
        await currentSchool.RefreshAsync(ct);
        return relative;
    }

    public async Task RemoveLogoAsync(CancellationToken ct = default)
    {
        user.Demand(Permissions.School.Manage);
        await using var db = dbFactory.Create();
        var s = await db.Schools.SingleAsync(ct);
        if (paths.ResolveUpload(s.LogoPath) is { } file && File.Exists(file)) File.Delete(file);
        s.LogoPath = null;
        await db.SaveChangesAsync(ct);
        await currentSchool.RefreshAsync(ct);
    }
}
