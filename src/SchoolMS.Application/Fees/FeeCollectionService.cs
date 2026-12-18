using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Fees;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Fees;

/// <summary>Fee collection: find an account, record payments (oldest dues first, late fine at payment time), reverse payments.</summary>
public sealed class FeeCollectionService(
    IAppDbContextFactory dbFactory,
    ICurrentUser user,
    ISequenceGenerator sequences,
    IClock clock,
    IValidator<PaymentRequest> validator)
{
    public const string FineDescription = "Late payment fine";

    /// <summary>Search by voucher no, admission no, family code, guardian mobile or name.</summary>
    public async Task<IReadOnlyList<AccountPick>> FindAsync(string? term, int max = 15, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Collect);
        var t = term.Clean()?.ToLower();
        if (t is null) return [];
        await using var db = dbFactory.Create();

        var byVoucher = await db.FeeVouchers.Where(v => v.VoucherNo.ToLower() == t).Select(v => (Guid?)v.StudentId).FirstOrDefaultAsync(ct);
        IQueryable<Student> q;
        if (byVoucher is { } vid) q = db.Students.Where(s => s.Id == vid);
        else
        {
            var mobile = Validation.NormaliseMobile(term) ?? "~";
            q = db.Students.Where(s => s.AdmissionNo.ToLower() == t || s.Family!.Code.ToLower() == t || s.Guardian!.Mobile == mobile
                                       || s.FullName.ToLower().Contains(t));
        }
        var ids = await q.OrderBy(s => s.Status).ThenBy(s => s.FullName).Take(max).Select(s => s.Id).ToListAsync(ct);
        return await PicksAsync(db, ids, ct);
    }

    private static async Task<List<AccountPick>> PicksAsync(IAppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var sessionId = await db.AcademicSessions.Where(s => s.IsActive).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        var students = await db.Students.AsNoTracking().Where(s => ids.Contains(s.Id)).Select(s => new
        {
            s.Id, s.AdmissionNo, s.FullName, s.FatherName, s.FamilyId, FamilyCode = s.Family!.Code, s.Status,
            Label = s.Enrollments.Where(e => e.SessionId == sessionId).Select(e => e.Section!.Class!.Name + " - " + e.Section.Name).FirstOrDefault(),
        }).ToListAsync(ct);
        var balances = (await FeeQueries.LinesAsync(db, ids, ct)).GroupBy(l => l.StudentId).ToDictionary(g => g.Key, g => g.Sum(l => l.Balance));
        return ids.Select(id => students.FirstOrDefault(s => s.Id == id)).Where(s => s is not null)
            .Select(s => new AccountPick(s!.Id, s.AdmissionNo, s.FullName, s.FatherName, s.Label, s.FamilyId, s.FamilyCode, s.Status, balances.GetValueOrDefault(s.Id)))
            .ToList();
    }

    public async Task<AccountSummary> GetAccountAsync(Guid studentId, bool family, DateOnly? asOf = null, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.View);
        var date = asOf ?? clock.Today;
        await using var db = dbFactory.Create();
        var memberIds = await MemberIdsAsync(db, studentId, family, ct);
        var picks = await PicksAsync(db, memberIds, ct);
        var settings = await FeeQueries.SettingsAsync(db, ct);
        var lines = await FeeQueries.LinesAsync(db, memberIds, ct);
        var voucherIds = lines.Select(l => l.VoucherId).Distinct().ToList();
        var info = await db.FeeVouchers.AsNoTracking().Where(v => voucherIds.Contains(v.Id))
            .Select(v => new { v.Id, v.VoucherNo, v.StudentId, v.Student!.FullName, v.Month, v.DueDate }).ToDictionaryAsync(v => v.Id, ct);

        var vouchers = lines.GroupBy(l => l.VoucherId)
            .Select(g =>
            {
                var v = info[g.Key];
                var net = g.Sum(l => l.Net);
                var paid = g.Sum(l => l.Paid);
                var hasFine = g.Any(l => l.Kind == VoucherLineKind.Fine);
                var fine = !hasFine && net - paid > 0 ? FeeCalculator.LateFine(settings, v.DueDate, date) : 0;
                return new AccountVoucher(v.Id, v.VoucherNo, v.StudentId, v.FullName, v.Month, v.DueDate, net, paid, fine);
            })
            .Where(v => v.Balance > 0)
            .OrderBy(v => v.Month).ThenBy(v => v.StudentName).ToList();

        var payments = await PaymentRowsAsync(db, db.Payments.Where(p => memberIds.Contains(p.StudentId)).OrderByDescending(p => p.CreatedAt).Take(10), ct);
        var self = picks.First(p => p.StudentId == studentId);
        return new AccountSummary(self, family && memberIds.Count > 1, picks, vouchers, payments);
    }

    private static async Task<List<Guid>> MemberIdsAsync(IAppDbContext db, Guid studentId, bool family, CancellationToken ct)
    {
        var familyId = await db.Students.Where(s => s.Id == studentId).Select(s => (Guid?)s.FamilyId).FirstOrDefaultAsync(ct)
                       ?? throw new NotFoundException("Student");
        if (!family) return [studentId];
        var ids = await db.Students.Where(s => s.FamilyId == familyId).OrderBy(s => s.DateOfBirth).Select(s => s.Id).ToListAsync(ct);
        ids.Remove(studentId);
        ids.Insert(0, studentId);
        return ids;
    }

    /// <summary>Records a payment. Late fines are added to overdue vouchers first, then the amount is allocated oldest dues first.</summary>
    public async Task<Guid> CollectAsync(PaymentRequest r, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Collect);
        if (r.WaiveFine) user.Demand(Permissions.Fees.Reverse);
        await validator.ValidateAndThrowAsync(r, ct);
        if (r.Date > clock.Today) throw new BusinessRuleException("The payment date cannot be in the future.");

        await using var db = dbFactory.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var memberIds = await MemberIdsAsync(db, r.StudentId, r.Family, ct);
        var settings = await FeeQueries.SettingsAsync(db, ct);
        var lines = await FeeQueries.LinesAsync(db, memberIds, ct);

        if (!r.WaiveFine)
        {
            foreach (var g in lines.GroupBy(l => l.VoucherId).ToList())
            {
                var first = g.First();
                if (g.Any(l => l.Kind == VoucherLineKind.Fine) || g.Sum(l => l.Balance) <= 0) continue;
                var fine = FeeCalculator.LateFine(settings, first.DueDate, r.Date);
                if (fine <= 0) continue;
                var line = new FeeVoucherLine
                {
                    VoucherId = g.Key, Kind = VoucherLineKind.Fine, Description = FineDescription,
                    Amount = fine, Net = fine, SortOrder = VoucherService.FineSortOrder,
                };
                db.FeeVoucherLines.Add(line);
                lines.Add(new FeeQueries.LineInfo
                {
                    LineId = line.Id, VoucherId = g.Key, StudentId = first.StudentId, Month = first.Month, DueDate = first.DueDate,
                    SortOrder = line.SortOrder, Kind = VoucherLineKind.Fine, Net = fine,
                });
            }
        }

        var outstanding = lines.Sum(l => l.Balance);
        if (outstanding <= 0) throw new BusinessRuleException("Nothing is due on this account.");
        if (r.Amount > outstanding)
            throw new BusinessRuleException($"The amount is more than the total due ({Money.Format(outstanding)}).");

        var allocations = FeeCalculator.Allocate(lines.Select(l => new FeeCalculator.DueLine(l.LineId, l.Month, l.SortOrder, l.Balance)), r.Amount);
        var familyId = r.Family ? await db.Students.Where(s => s.Id == r.StudentId).Select(s => (Guid?)s.FamilyId).FirstAsync(ct) : null;
        var payment = new Payment
        {
            ReceiptNo = $"RCP-{await sequences.NextAsync(db, SequenceKeys.Receipt, ct):000000}",
            StudentId = r.StudentId, FamilyId = familyId, Date = r.Date, Amount = r.Amount,
            Method = r.Method, Reference = r.Reference.Clean(), Remarks = r.Remarks.Clean(),
        };
        foreach (var (lineId, amount) in allocations) payment.Allocations.Add(new PaymentAllocation { VoucherLineId = lineId, Amount = amount });
        db.Payments.Add(payment);
        await db.SaveChangesAsync(ct);

        await FeeQueries.RefreshStatusAsync(db, lines.Select(l => l.VoucherId).Distinct().ToList(), ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return payment.Id;
    }

    /// <summary>Reverses a payment (Admin/Principal). The dues it settled become outstanding again.</summary>
    public async Task ReverseAsync(Guid paymentId, string reason, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Reverse);
        if (reason.Clean() is not { Length: >= 5 } why) throw new BusinessRuleException("Give a reason for the reversal (at least 5 characters).");
        await using var db = dbFactory.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var p = await db.Payments.FirstOrDefaultAsync(x => x.Id == paymentId, ct) ?? throw new NotFoundException("Payment");
        if (p.IsReversed) throw new BusinessRuleException("This payment has already been reversed.");
        p.IsReversed = true;
        p.ReversedAt = clock.UtcNow;
        p.ReversedBy = user.UserName;
        p.ReversalReason = why;
        await db.SaveChangesAsync(ct);
        var voucherIds = await db.PaymentAllocations.Where(a => a.PaymentId == paymentId).Select(a => a.VoucherLine!.VoucherId).Distinct().ToListAsync(ct);
        await FeeQueries.RefreshStatusAsync(db, voucherIds, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<PaymentRow> GetPaymentAsync(Guid id, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.View);
        await using var db = dbFactory.Create();
        return (await PaymentRowsAsync(db, db.Payments.Where(p => p.Id == id), ct)).FirstOrDefault() ?? throw new NotFoundException("Payment");
    }

    internal static async Task<List<PaymentRow>> PaymentRowsAsync(IAppDbContext db, IQueryable<Payment> query, CancellationToken ct)
    {
        var sessionId = await db.AcademicSessions.Where(s => s.IsActive).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        var rows = await query.AsNoTracking().Select(p => new
        {
            p.Id, p.ReceiptNo, p.Date, p.StudentId, p.Student!.FullName, p.Student.AdmissionNo,
            Label = p.Student.Enrollments.Where(e => e.SessionId == sessionId).Select(e => e.Section!.Class!.Name + " - " + e.Section.Name).FirstOrDefault(),
            p.Amount, p.Method, p.Reference, p.CreatedBy, IsFamily = p.FamilyId != null, p.IsReversed, p.ReversalReason,
        }).ToListAsync(ct);
        return rows.Select(p => new PaymentRow(p.Id, p.ReceiptNo, p.Date, p.StudentId, p.FullName, p.AdmissionNo, p.Label, p.Amount, p.Method,
            p.Reference, p.CreatedBy, p.IsFamily, p.IsReversed, p.ReversalReason)).ToList();
    }
}
