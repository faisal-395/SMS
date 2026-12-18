using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Payroll;

namespace SchoolMS.Application.Payroll;

/// <summary>Allowances, deductions and the absence rule.</summary>
public sealed class PayrollSetupService(IAppDbContextFactory dbFactory, ICurrentUser user,
    IValidator<SalaryComponentModel> componentValidator, IValidator<PayrollSettingsModel> settingsValidator)
{
    public async Task<IReadOnlyList<SalaryComponentRow>> ComponentsAsync(CancellationToken ct = default)
    {
        user.Demand(Permissions.Payroll.Manage);
        await using var db = dbFactory.Create();
        return await db.SalaryComponents.AsNoTracking()
            .OrderBy(c => c.StaffId != null).ThenBy(c => c.Kind).ThenBy(c => c.Name)
            .Select(c => new SalaryComponentRow(c.Id, c.Name, c.Kind, c.CalcType, c.Amount, c.StaffId, c.Staff!.FullName, c.IsActive))
            .ToListAsync(ct);
    }

    public async Task<Guid> SaveComponentAsync(SalaryComponentModel m, CancellationToken ct = default)
    {
        user.Demand(Permissions.Payroll.Manage);
        await componentValidator.ValidateAndThrowAsync(m, ct);
        await using var db = dbFactory.Create();
        var name = m.Name.Trim();
        if (await db.SalaryComponents.AnyAsync(c => c.Id != m.Id && c.StaffId == m.StaffId && c.Name.ToLower() == name.ToLower(), ct))
            throw new BusinessRuleException($"'{name}' already exists{(m.StaffId is null ? "" : " for this staff member")}.");
        if (m.StaffId is { } sid && !await db.Staff.AnyAsync(s => s.Id == sid, ct)) throw new NotFoundException("Staff member");
        SalaryComponent c;
        if (m.Id is { } id)
        {
            c = await db.SalaryComponents.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Salary component");
        }
        else
        {
            c = db.SalaryComponents.Add(new SalaryComponent()).Entity;
        }
        c.Name = name;
        c.Kind = m.Kind;
        c.CalcType = m.CalcType;
        c.Amount = m.Amount;
        c.StaffId = m.StaffId;
        c.IsActive = m.IsActive;
        await db.SaveChangesAsync(ct);
        return c.Id;
    }

    /// <summary>Removes a component. Slips already generated keep their lines.</summary>
    public async Task DeleteComponentAsync(Guid id, CancellationToken ct = default)
    {
        user.Demand(Permissions.Payroll.Manage);
        await using var db = dbFactory.Create();
        var c = await db.SalaryComponents.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Salary component");
        c.IsDeleted = true;
        await db.SaveChangesAsync(ct);
    }

    public async Task<PayrollSettingsModel> GetSettingsAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var s = await db.PayrollSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        return s is null
            ? new PayrollSettingsModel()
            : new PayrollSettingsModel { DeductAbsences = s.DeductAbsences, FreeAbsencesPerMonth = s.FreeAbsencesPerMonth, LatesPerAbsence = s.LatesPerAbsence, DeductLeave = s.DeductLeave };
    }

    public async Task SaveSettingsAsync(PayrollSettingsModel m, CancellationToken ct = default)
    {
        user.Demand(Permissions.Payroll.Manage);
        await settingsValidator.ValidateAndThrowAsync(m, ct);
        await using var db = dbFactory.Create();
        var s = await db.PayrollSettings.FirstOrDefaultAsync(ct) ?? db.PayrollSettings.Add(new PayrollSettings()).Entity;
        s.DeductAbsences = m.DeductAbsences;
        s.FreeAbsencesPerMonth = m.FreeAbsencesPerMonth;
        s.LatesPerAbsence = m.LatesPerAbsence;
        s.DeductLeave = m.DeductLeave;
        await db.SaveChangesAsync(ct);
    }

    internal static async Task<AbsenceRule> RuleAsync(IAppDbContext db, CancellationToken ct)
    {
        var s = await db.PayrollSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        return s is null ? AbsenceRule.Default : new AbsenceRule(s.DeductAbsences, s.FreeAbsencesPerMonth, s.LatesPerAbsence, s.DeductLeave);
    }
}
