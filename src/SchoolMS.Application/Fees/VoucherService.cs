using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Fees;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Fees;

/// <summary>Monthly voucher generation (idempotent), one-off charges and voucher lookups.</summary>
public sealed class VoucherService(
    IAppDbContextFactory dbFactory,
    ICurrentUser user,
    ISequenceGenerator sequences,
    IClock clock,
    IValidator<ChargeModel> chargeValidator)
{
    public const int ChargeSortStart = 100;
    public const int FineSortOrder = 1000;

    /// <summary>
    /// Generates (or refreshes) one voucher per active student for the month. Vouchers with any payment are never touched.
    /// </summary>
    public async Task<GenerateResult> GenerateAsync(GenerateRequest request, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Generate);
        await using var db = dbFactory.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var result = await GenerateCoreAsync(db, request.SessionId, FeeCalculator.MonthStart(request.Month), request.ClassIds, request.StudentIds, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private async Task<GenerateResult> GenerateCoreAsync(
        IAppDbContext db, Guid sessionId, DateOnly month, IReadOnlyCollection<Guid>? classIds, IReadOnlyCollection<Guid>? studentIds, CancellationToken ct)
    {
        var session = await db.AcademicSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sessionId, ct) ?? throw new NotFoundException("Session");
        if (month < FeeCalculator.MonthStart(session.StartDate) || month > FeeCalculator.MonthStart(session.EndDate))
            throw new BusinessRuleException($"{FeeLabels.Month(month)} is outside session {session.Name}.");

        var settings = await FeeQueries.SettingsAsync(db, ct);
        var heads = await db.FeeHeads.AsNoTracking().Where(h => h.IsActive).OrderBy(h => h.DisplayOrder).ToListAsync(ct);
        var structure = await db.FeeStructures.AsNoTracking().Where(s => s.SessionId == sessionId).ToListAsync(ct);
        if (structure.Count == 0)
            throw new BusinessRuleException($"There is no fee structure for {session.Name}. Set it up under Fees → Fee structure first.");

        var q = db.Enrollments.AsNoTracking().Where(e => e.SessionId == sessionId && e.Student!.Status == StudentStatus.Active);
        if (classIds is { Count: > 0 }) q = q.Where(e => classIds.Contains(e.Section!.ClassId));
        if (studentIds is { Count: > 0 }) q = q.Where(e => studentIds.Contains(e.StudentId));
        var enrollments = await q.Select(e => new { e.StudentId, e.SectionId, e.Section!.ClassId, e.Student!.FamilyId, e.Student.AdmissionDate }).ToListAsync(ct);
        if (enrollments.Count == 0) return new GenerateResult(0, 0, 0, 0);

        var ids = enrollments.Select(e => e.StudentId).ToList();
        var familyIds = enrollments.Select(e => e.FamilyId).Distinct().ToList();
        var rank = await SiblingRanksAsync(db, sessionId, familyIds, ct);
        var concessions = await db.Concessions.AsNoTracking()
            .Where(c => ids.Contains(c.StudentId) && (c.ValidUntil == null || c.ValidUntil >= month)).ToListAsync(ct);
        var existing = await db.FeeVouchers.Include(v => v.Lines).Where(v => ids.Contains(v.StudentId) && v.Month == month)
            .ToDictionaryAsync(v => v.StudentId, ct);
        var oneTimeHeadIds = heads.Where(h => h.Frequency == FeeFrequency.OneTime).Select(h => h.Id).ToList();
        var oneTimeBilled = (await db.FeeVoucherLines
                .Where(l => l.FeeHeadId != null && oneTimeHeadIds.Contains(l.FeeHeadId.Value) && ids.Contains(l.Voucher!.StudentId) && l.Voucher.Month != month)
                .Select(l => new { l.Voucher!.StudentId, HeadId = l.FeeHeadId!.Value }).ToListAsync(ct))
            .Select(x => (x.StudentId, x.HeadId)).ToHashSet();
        var charges = await db.StudentCharges.AsNoTracking().Where(c => ids.Contains(c.StudentId) && c.Month == month)
            .OrderBy(c => c.CreatedAt).ToListAsync(ct);
        var lines = await FeeQueries.LinesAsync(db, ids, ct);
        var arrears = lines.Where(l => l.Month < month).GroupBy(l => l.StudentId).ToDictionary(g => g.Key, g => g.Sum(l => l.Balance));
        var paidVouchers = lines.Where(l => l.Paid > 0).Select(l => l.VoucherId).ToHashSet();

        var dueDate = FeeCalculator.DueDate(month, settings.DueDay);
        int created = 0, updated = 0, kept = 0, skipped = 0;
        foreach (var e in enrollments)
        {
            existing.TryGetValue(e.StudentId, out var voucher);
            if (voucher is not null && paidVouchers.Contains(voucher.Id)) { kept++; continue; }

            var newLines = new List<FeeVoucherLine>();
            var amounts = structure.Where(s => s.ClassId == e.ClassId).ToDictionary(s => s.FeeHeadId, s => s.Amount);
            var order = 0;
            foreach (var head in heads)
            {
                if (!amounts.TryGetValue(head.Id, out var gross) || gross <= 0) continue;
                var applies = head.Frequency == FeeFrequency.OneTime
                    ? FeeCalculator.OneTimeApplies(e.AdmissionDate, month, session.StartDate, oneTimeBilled.Contains((e.StudentId, head.Id)))
                    : FeeCalculator.AppliesInMonth(head.Frequency, head.MonthList, month, session.StartDate);
                if (!applies) continue;

                var own = concessions.Where(c => c.StudentId == e.StudentId && c.FeeHeadId == head.Id).ToList();
                var sibling = head.SiblingDiscount && own.All(c => c.Reason != ConcessionReason.Sibling)
                    ? FeeCalculator.SiblingPercent(rank.GetValueOrDefault(e.StudentId, 1), settings) : 0;
                var discount = FeeCalculator.Discount(gross, own.Select(c => (c.Kind, c.Value)), sibling);
                newLines.Add(new FeeVoucherLine
                {
                    Kind = VoucherLineKind.Fee, FeeHeadId = head.Id, Description = head.Name,
                    Amount = gross, Discount = discount, Net = gross - discount, SortOrder = ++order,
                });
            }
            var ci = ChargeSortStart;
            foreach (var c in charges.Where(c => c.StudentId == e.StudentId))
            {
                newLines.Add(new FeeVoucherLine
                {
                    Kind = VoucherLineKind.Charge, ChargeId = c.Id, FeeHeadId = c.FeeHeadId, Description = c.Description,
                    Amount = c.Amount, Net = c.Amount, SortOrder = ci++,
                });
            }

            if (newLines.Count == 0)
            {
                if (voucher is not null) { CancelTracked(db, voucher); updated++; }
                else skipped++;
                continue;
            }

            if (voucher is null)
            {
                voucher = new FeeVoucher
                {
                    VoucherNo = $"{month:yyMM}-{await sequences.NextAsync(db, SequenceKeys.Voucher(month.Year % 100 * 100 + month.Month), ct):0000}",
                    SessionId = sessionId, StudentId = e.StudentId, Month = month, IssueDate = clock.Today,
                };
                db.FeeVouchers.Add(voucher);
                created++;
            }
            else
            {
                // Keep late-fine lines (a reversed late payment leaves its fine due).
                foreach (var old in voucher.Lines.Where(l => l.Kind != VoucherLineKind.Fine).ToList()) db.FeeVoucherLines.Remove(old);
                updated++;
            }
            voucher.SectionId = e.SectionId;
            voucher.DueDate = dueDate;
            voucher.Arrears = Math.Max(0, arrears.GetValueOrDefault(e.StudentId));
            voucher.Status = newLines.Sum(l => l.Net) + voucher.Lines.Where(l => l.Kind == VoucherLineKind.Fine).Sum(l => l.Net) <= 0
                ? VoucherStatus.Paid : VoucherStatus.Unpaid;
            foreach (var l in newLines) { l.Voucher = voucher; db.FeeVoucherLines.Add(l); }
        }

        await db.SaveChangesAsync(ct);
        return new GenerateResult(created, updated, kept, skipped);
    }

    /// <summary>Family rank (1 = eldest) of every active student enrolled in the session in these families.</summary>
    internal static async Task<Dictionary<Guid, int>> SiblingRanksAsync(IAppDbContext db, Guid sessionId, IReadOnlyCollection<Guid> familyIds, CancellationToken ct)
    {
        var members = await db.Enrollments.AsNoTracking()
            .Where(e => e.SessionId == sessionId && e.Student!.Status == StudentStatus.Active && familyIds.Contains(e.Student.FamilyId))
            .Select(e => new { e.StudentId, e.Student!.FamilyId, e.Student.DateOfBirth, e.Student.AdmissionDate, e.Student.AdmissionNo })
            .ToListAsync(ct);
        return members.GroupBy(m => m.FamilyId)
            .SelectMany(g => g.OrderBy(m => m.DateOfBirth ?? DateOnly.MaxValue).ThenBy(m => m.AdmissionDate).ThenBy(m => m.AdmissionNo)
                .Select((m, i) => (m.StudentId, Rank: i + 1)))
            .ToDictionary(x => x.StudentId, x => x.Rank);
    }

    private static void CancelTracked(IAppDbContext db, FeeVoucher voucher)
    {
        foreach (var l in voucher.Lines.ToList()) db.FeeVoucherLines.Remove(l);
        voucher.Status = VoucherStatus.Cancelled;
        db.FeeVouchers.Remove(voucher);
    }

    /// <summary>Cancels an unpaid voucher (it can be generated again later).</summary>
    public async Task CancelAsync(Guid voucherId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Generate);
        await using var db = dbFactory.Create();
        var v = await db.FeeVouchers.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == voucherId, ct) ?? throw new NotFoundException("Voucher");
        var lineIds = v.Lines.Select(l => l.Id).ToList();
        if (await db.PaymentAllocations.AnyAsync(a => lineIds.Contains(a.VoucherLineId) && !a.Payment!.IsReversed, ct))
            throw new BusinessRuleException("This voucher has payments. Reverse them first.");
        CancelTracked(db, v);
        await db.SaveChangesAsync(ct);
    }

    // ---- One-off charges ----

    public async Task<IReadOnlyList<ChargeRow>> ListChargesAsync(Guid studentId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.View);
        await using var db = dbFactory.Create();
        var charges = await db.StudentCharges.AsNoTracking().Where(c => c.StudentId == studentId).OrderByDescending(c => c.Month).ToListAsync(ct);
        var chargeIds = charges.Select(c => c.Id).ToList();
        var billed = await db.FeeVoucherLines.AsNoTracking().Where(l => l.ChargeId != null && chargeIds.Contains(l.ChargeId.Value))
            .Select(l => new { ChargeId = l.ChargeId!.Value, l.Voucher!.VoucherNo, l.Voucher.Status }).ToListAsync(ct);
        return charges.Select(c =>
        {
            var b = billed.FirstOrDefault(x => x.ChargeId == c.Id);
            return new ChargeRow(c.Id, c.Description, c.Amount, c.Month, b?.VoucherNo, b is not null && b.Status != VoucherStatus.Unpaid);
        }).ToList();
    }

    /// <summary>Adds a charge for a month. If that month's voucher exists and is unpaid it is refreshed at once.</summary>
    public async Task<Guid> AddChargeAsync(ChargeModel model, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Generate);
        await chargeValidator.ValidateAndThrowAsync(model, ct);
        var month = FeeCalculator.MonthStart(model.Month);
        await using var db = dbFactory.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await db.Students.AnyAsync(s => s.Id == model.StudentId, ct)) throw new NotFoundException("Student");
        var voucher = await db.FeeVouchers.AsNoTracking().Where(v => v.StudentId == model.StudentId && v.Month == month)
            .Select(v => new { v.Id, v.SessionId }).FirstOrDefaultAsync(ct);
        if (voucher is not null && await HasPaymentsAsync(db, voucher.Id, ct))
            throw new BusinessRuleException($"The {FeeLabels.Month(month)} voucher already has a payment. Add the charge to next month.");

        var charge = new StudentCharge
        {
            StudentId = model.StudentId, FeeHeadId = model.FeeHeadId, Description = model.Description.Trim(),
            Amount = Money.Round(model.Amount), Month = month,
        };
        db.StudentCharges.Add(charge);
        await db.SaveChangesAsync(ct);
        if (voucher is not null) await GenerateCoreAsync(db, voucher.SessionId, month, null, [model.StudentId], ct);
        await tx.CommitAsync(ct);
        return charge.Id;
    }

    public async Task DeleteChargeAsync(Guid chargeId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Generate);
        await using var db = dbFactory.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var charge = await db.StudentCharges.FirstOrDefaultAsync(c => c.Id == chargeId, ct) ?? throw new NotFoundException("Charge");
        var voucher = await db.FeeVouchers.AsNoTracking().Where(v => v.StudentId == charge.StudentId && v.Month == charge.Month)
            .Select(v => new { v.Id, v.SessionId }).FirstOrDefaultAsync(ct);
        if (voucher is not null && await HasPaymentsAsync(db, voucher.Id, ct))
            throw new BusinessRuleException("This charge is on a voucher that has payments, so it cannot be removed.");
        db.StudentCharges.Remove(charge);
        await db.SaveChangesAsync(ct);
        if (voucher is not null) await GenerateCoreAsync(db, voucher.SessionId, charge.Month, null, [charge.StudentId], ct);
        await tx.CommitAsync(ct);
    }

    private static Task<bool> HasPaymentsAsync(IAppDbContext db, Guid voucherId, CancellationToken ct) =>
        db.PaymentAllocations.AnyAsync(a => a.VoucherLine!.VoucherId == voucherId && !a.Payment!.IsReversed, ct);

    // ---- Lookups ----

    public async Task<PagedResult<VoucherRow>> ListAsync(VoucherFilter filter, PageRequest page, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.View);
        await using var db = dbFactory.Create();
        var q = db.FeeVouchers.AsNoTracking();
        if (filter.Month is { } m) q = q.Where(v => v.Month == FeeCalculator.MonthStart(m));
        if (filter.SectionId is { } sec) q = q.Where(v => v.SectionId == sec);
        else if (filter.ClassId is { } cls) q = q.Where(v => v.Section!.ClassId == cls);
        if (filter.Status is { } st) q = q.Where(v => v.Status == st);
        if (filter.StudentId is { } sid) q = q.Where(v => v.StudentId == sid);
        if (filter.Search.Clean() is { } term)
        {
            var t = term.ToLower();
            q = q.Where(v => v.VoucherNo.ToLower() == t || v.Student!.AdmissionNo.ToLower() == t || v.Student.FullName.ToLower().Contains(t));
        }

        var total = await q.CountAsync(ct);
        q = page.SortBy switch
        {
            "VoucherNo" => page.Descending ? q.OrderByDescending(v => v.VoucherNo) : q.OrderBy(v => v.VoucherNo),
            "StudentName" => page.Descending ? q.OrderByDescending(v => v.Student!.FullName) : q.OrderBy(v => v.Student!.FullName),
            "Month" => page.Descending ? q.OrderByDescending(v => v.Month) : q.OrderBy(v => v.Month),
            _ => filter.StudentId is null
                ? q.OrderByDescending(v => v.Month).ThenBy(v => v.Section!.Class!.DisplayOrder).ThenBy(v => v.Section!.Name).ThenBy(v => v.Student!.FullName)
                : q.OrderByDescending(v => v.Month),
        };
        var rows = await q.Page(page).Select(v => new
        {
            v.Id, v.VoucherNo, v.StudentId, v.Student!.AdmissionNo, v.Student.FullName,
            ClassName = v.Section!.Class!.Name, SectionName = v.Section.Name, v.Month, v.DueDate, v.Status,
        }).ToListAsync(ct);
        var ids = rows.Select(r => r.Id).ToList();
        var totals = await FeeQueries.VoucherTotalsAsync(db, db.FeeVouchers.Where(v => ids.Contains(v.Id)), ct);
        return new PagedResult<VoucherRow>(rows.Select(r =>
        {
            var t = totals.GetValueOrDefault(r.Id) ?? new FeeQueries.Totals(0, 0);
            return new VoucherRow(r.Id, r.VoucherNo, r.StudentId, r.AdmissionNo, r.FullName, FeeQueries.ClassLabel(r.ClassName, r.SectionName),
                r.Month, r.DueDate, t.Net, t.Paid, r.Status);
        }).ToList(), total);
    }

    public async Task<VoucherDetail> GetAsync(Guid voucherId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.View);
        await using var db = dbFactory.Create();
        var v = await db.FeeVouchers.AsNoTracking().Where(x => x.Id == voucherId).Select(x => new
        {
            x.Id, x.VoucherNo, x.StudentId, x.Student!.AdmissionNo, x.Student.FullName, ClassName = x.Section!.Class!.Name,
            SectionName = x.Section.Name, x.Month, x.DueDate, x.Status, x.Arrears,
        }).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Voucher");
        var lines = (await FeeQueries.LinesAsync(db, [v.StudentId], ct)).Where(l => l.VoucherId == voucherId).ToDictionary(l => l.LineId);
        var raw = await db.FeeVoucherLines.AsNoTracking().Where(l => l.VoucherId == voucherId).OrderBy(l => l.SortOrder).ToListAsync(ct);
        var rows = raw.Select(l => new VoucherLineRow(l.Description, l.Kind, l.Amount, l.Discount, l.Net, lines.GetValueOrDefault(l.Id)?.Paid ?? 0)).ToList();
        return new VoucherDetail(
            new VoucherRow(v.Id, v.VoucherNo, v.StudentId, v.AdmissionNo, v.FullName, FeeQueries.ClassLabel(v.ClassName, v.SectionName),
                v.Month, v.DueDate, rows.Sum(r => r.Net), rows.Sum(r => r.Paid), v.Status),
            v.Arrears, rows);
    }

    /// <summary>Months that have vouchers, newest first.</summary>
    public async Task<IReadOnlyList<DateOnly>> MonthsAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.FeeVouchers.Select(v => v.Month).Distinct().OrderByDescending(m => m).ToListAsync(ct);
    }
}
