using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Students;

public sealed class WithdrawalModel
{
    public Guid StudentId { get; set; }
    public DateOnly WithdrawalDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string Reason { get; set; } = StudentLists.WithdrawalReasons[0];
    public string Conduct { get; set; } = "Good";
    public string? Remarks { get; set; }
    /// <summary>Must be ticked when fees are outstanding.</summary>
    public bool AcknowledgeDues { get; set; }
}

public sealed class WithdrawalValidator : AbstractValidator<WithdrawalModel>
{
    public WithdrawalValidator()
    {
        RuleFor(x => x.StudentId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Conduct).NotEmpty().MaximumLength(50);
    }
}

public sealed class WithdrawalService(
    IAppDbContextFactory dbFactory,
    ICurrentUser user,
    ISequenceGenerator sequences,
    IStudentBalanceProvider balances,
    IValidator<WithdrawalModel> validator)
{
    public Task<decimal> OutstandingAsync(Guid studentId, CancellationToken ct = default) => balances.GetOutstandingAsync(studentId, ct);

    public async Task<Guid> WithdrawAsync(WithdrawalModel model, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.Withdraw);
        await validator.ValidateAndThrowAsync(model, ct);
        var dues = await balances.GetOutstandingAsync(model.StudentId, ct);
        if (dues > 0 && !model.AcknowledgeDues)
            throw new BusinessRuleException($"This student has {Money.Format(dues)} outstanding. Tick the confirmation to withdraw anyway.");

        await using var db = dbFactory.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == model.StudentId, ct) ?? throw new NotFoundException("Student");
        if (student.Status != StudentStatus.Active) throw new BusinessRuleException("Only active students can be withdrawn.");

        var lastClass = await db.Enrollments.Where(e => e.StudentId == student.Id)
            .OrderByDescending(e => e.Session!.StartDate)
            .Select(e => e.Section!.Class!.Name + " - " + e.Section.Name)
            .FirstOrDefaultAsync(ct);

        var withdrawal = new Withdrawal
        {
            StudentId = student.Id,
            WithdrawalDate = model.WithdrawalDate,
            Reason = model.Reason.Trim(),
            Conduct = model.Conduct.Trim(),
            Remarks = model.Remarks.Clean(),
            LastClass = lastClass,
            OutstandingDues = dues,
            SlcNo = $"SLC-{await sequences.NextAsync(db, SequenceKeys.Slc, ct):0000}",
        };
        db.Withdrawals.Add(withdrawal);
        student.Status = StudentStatus.Withdrawn;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return withdrawal.Id;
    }

    /// <summary>Re-admits a withdrawn student (the withdrawal record is kept but voided).</summary>
    public async Task ReadmitAsync(Guid studentId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.Withdraw);
        await using var db = dbFactory.Create();
        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == studentId, ct) ?? throw new NotFoundException("Student");
        if (student.Status != StudentStatus.Withdrawn) throw new BusinessRuleException("This student is not withdrawn.");
        var withdrawal = await db.Withdrawals.Where(w => w.StudentId == studentId).OrderByDescending(w => w.CreatedAt).FirstOrDefaultAsync(ct);
        if (withdrawal is not null) db.Withdrawals.Remove(withdrawal);
        student.Status = StudentStatus.Active;
        await db.SaveChangesAsync(ct);
    }
}
