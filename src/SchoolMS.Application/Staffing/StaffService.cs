using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Staffing;

namespace SchoolMS.Application.Staffing;

public sealed record StaffRow(
    Guid Id, string EmployeeNo, string FullName, string? FatherName, string? Cnic, string? Mobile,
    string Designation, string? Qualification, DateOnly JoinDate, decimal BasicSalary, StaffStatus Status,
    bool IsTeacher, Guid? UserId);

/// <summary>What a staff member teaches in the active session.</summary>
public sealed record StaffTeaching(string? SessionName, IReadOnlyList<string> ClassTeacherOf, IReadOnlyList<(string Section, string Subject)> Subjects);

public sealed class StaffModel
{
    public Guid? Id { get; set; }
    public string EmployeeNo { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? FatherName { get; set; }
    public string? Cnic { get; set; }
    public string? Mobile { get; set; }
    public string? Address { get; set; }
    public string Designation { get; set; } = "Teacher";
    public string? Qualification { get; set; }
    public DateOnly JoinDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public decimal BasicSalary { get; set; }
    public StaffStatus Status { get; set; } = StaffStatus.Active;
    public bool IsTeacher { get; set; } = true;
    public Guid? UserId { get; set; }
}

public sealed class StaffValidator : AbstractValidator<StaffModel>
{
    public StaffValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.FatherName).MaximumLength(150);
        RuleFor(x => x.Cnic).Matches(Validation.CnicPattern).When(x => !string.IsNullOrWhiteSpace(x.Cnic))
            .WithMessage("CNIC must look like 35202-1234567-1.");
        RuleFor(x => x.Mobile).Matches(Validation.MobilePattern).When(x => !string.IsNullOrWhiteSpace(x.Mobile))
            .WithMessage("Mobile must look like 0300-1234567.");
        RuleFor(x => x.Designation).NotEmpty().MaximumLength(100);
        RuleFor(x => x.BasicSalary).GreaterThanOrEqualTo(0);
    }
}

public sealed class StaffService(IAppDbContextFactory dbFactory, ICurrentUser user, IIdentityService identity,
    ICurrentSchool school, IValidator<StaffModel> validator)
{
    public async Task<IReadOnlyList<StaffRow>> ListAsync(bool includeInactive = true, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var q = db.Staff.AsNoTracking();
        if (!includeInactive) q = q.Where(s => s.Status == StaffStatus.Active);
        return await q.OrderBy(s => s.FullName)
            .Select(s => new StaffRow(s.Id, s.EmployeeNo, s.FullName, s.FatherName, s.Cnic, s.Mobile, s.Designation,
                s.Qualification, s.JoinDate, s.BasicSalary, s.Status, s.IsTeacher, s.UserId))
            .ToListAsync(ct);
    }

    public async Task<StaffModel> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var s = await db.Staff.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Staff member");
        return new StaffModel
        {
            Id = s.Id, EmployeeNo = s.EmployeeNo, FullName = s.FullName, FatherName = s.FatherName, Cnic = s.Cnic,
            Mobile = s.Mobile, Address = s.Address, Designation = s.Designation, Qualification = s.Qualification,
            JoinDate = s.JoinDate, BasicSalary = s.BasicSalary, Status = s.Status, IsTeacher = s.IsTeacher, UserId = s.UserId,
        };
    }

    public async Task<StaffTeaching> TeachingAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var session = await db.AcademicSessions.AsNoTracking().OrderByDescending(s => s.IsActive).ThenByDescending(s => s.StartDate)
            .Select(s => new { s.Id, s.Name }).FirstOrDefaultAsync(ct);
        var classTeacher = await db.Sections.AsNoTracking().Where(s => s.ClassTeacherId == id)
            .OrderBy(s => s.Class!.DisplayOrder).ThenBy(s => s.Name).Select(s => s.Class!.Name + " - " + s.Name).ToListAsync(ct);
        var subjects = session is null ? [] : (await db.TeacherAssignments.AsNoTracking().Where(a => a.StaffId == id && a.SessionId == session.Id)
                .OrderBy(a => a.Section!.Class!.DisplayOrder).ThenBy(a => a.Section!.Name).ThenBy(a => a.Subject!.Name)
                .Select(a => new { Section = a.Section!.Class!.Name + " - " + a.Section.Name, Subject = a.Subject!.Name }).ToListAsync(ct))
            .Select(a => (a.Section, a.Subject)).ToList();
        return new StaffTeaching(session?.Name, classTeacher, subjects);
    }

    public async Task<string> NextEmployeeNoAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var count = await db.Staff.IgnoreQueryFilters([QueryFilters.SoftDelete]).CountAsync(ct);
        string candidate;
        do { candidate = $"EMP-{++count:000}"; }
        while (await db.Staff.AnyAsync(s => s.EmployeeNo == candidate, ct));
        return candidate;
    }

    public async Task<Guid> SaveAsync(StaffModel model, CancellationToken ct = default)
    {
        user.Demand(Permissions.Staff.Manage);
        await validator.ValidateAndThrowAsync(model, ct);
        await using var db = dbFactory.Create();
        if (string.IsNullOrWhiteSpace(model.EmployeeNo)) model.EmployeeNo = await NextEmployeeNoAsync(ct);
        var no = model.EmployeeNo.Trim().ToUpperInvariant();
        if (await db.Staff.AnyAsync(s => s.EmployeeNo == no && s.Id != model.Id, ct))
            throw new BusinessRuleException($"Employee no. {no} is already used.");

        Staff entity;
        if (model.Id is { } id)
        {
            entity = await db.Staff.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw new NotFoundException("Staff member");
        }
        else
        {
            entity = new Staff();
            db.Staff.Add(entity);
        }
        entity.EmployeeNo = no;
        entity.FullName = model.FullName.Trim();
        entity.FatherName = model.FatherName.Clean();
        entity.Cnic = model.Cnic.Clean();
        entity.Mobile = model.Mobile.Clean();
        entity.Address = model.Address.Clean();
        entity.Designation = model.Designation.Trim();
        entity.Qualification = model.Qualification.Clean();
        entity.JoinDate = model.JoinDate;
        entity.BasicSalary = model.BasicSalary;
        entity.Status = model.Status;
        entity.IsTeacher = model.IsTeacher;
        await db.SaveChangesAsync(ct);
        return entity.Id;
    }

    /// <summary>Creates a Teacher login linked to this staff member.</summary>
    public async Task CreateLoginAsync(Guid staffId, string userName, string password, string role = Roles.Teacher, CancellationToken ct = default)
    {
        user.Demand(Permissions.Admin.Users);
        await using var db = dbFactory.Create();
        var staff = await db.Staff.FirstOrDefaultAsync(s => s.Id == staffId, ct) ?? throw new NotFoundException("Staff member");
        if (staff.UserId is not null) throw new BusinessRuleException("This staff member already has a login.");
        var userId = await identity.CreateUserAsync(school.SchoolId, userName.Trim(), staff.FullName, null, password, [role], staff.Id, ct);
        staff.UserId = userId;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        user.Demand(Permissions.Staff.Manage);
        await using var db = dbFactory.Create();
        var entity = await db.Staff.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw new NotFoundException("Staff member");
        if (await db.TeacherAssignments.AnyAsync(t => t.StaffId == id, ct) || await db.Sections.AnyAsync(s => s.ClassTeacherId == id, ct))
            throw new BusinessRuleException("This person has teaching assignments. Mark them as Resigned instead of deleting.");
        db.Staff.Remove(entity);
        await db.SaveChangesAsync(ct);
    }
}
