using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Printing;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Fees;

namespace SchoolMS.Application.Fees;

public sealed record VoucherPrintRequest(DateOnly? Month = null, Guid? ClassId = null, Guid? SectionId = null, IReadOnlyCollection<Guid>? VoucherIds = null);

/// <summary>Builds voucher and receipt PDFs. Amounts are live: arrears and payments as of printing.</summary>
public sealed class FeePrintService(IAppDbContextFactory dbFactory, ICurrentUser user, ICurrentSchool school, StoragePaths paths, IPdfRenderer pdf)
{
    public async Task<byte[]> VouchersAsync(VoucherPrintRequest request, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.View);
        await using var db = dbFactory.Create();
        var settings = await FeeQueries.SettingsAsync(db, ct);

        var q = db.FeeVouchers.AsNoTracking();
        if (request.VoucherIds is { Count: > 0 } ids) q = q.Where(v => ids.Contains(v.Id));
        else
        {
            if (request.Month is not { } month) throw new BusinessRuleException("Choose a month to print.");
            var m = FeeCalculator.MonthStart(month);
            q = q.Where(v => v.Month == m);
            if (request.SectionId is { } sec) q = q.Where(v => v.SectionId == sec);
            else if (request.ClassId is { } cls) q = q.Where(v => v.Section!.ClassId == cls);
        }
        var selected = await LoadAsync(db, q, ct);
        if (selected.Count == 0) throw new BusinessRuleException("No vouchers match. Generate them first.");

        List<VoucherCopyData> copies;
        if (settings.FamilyVouchers)
        {
            // Pull in siblings' vouchers for the same months, and print each family once (with its eldest child's batch).
            var months = selected.Select(v => v.Month).Distinct().ToList();
            var families = selected.Select(v => v.FamilyId).Distinct().ToList();
            var all = await LoadAsync(db, db.FeeVouchers.AsNoTracking().Where(v => months.Contains(v.Month) && families.Contains(v.Student!.FamilyId)), ct);
            var selectedIds = selected.Select(v => v.Id).ToHashSet();
            copies = all.GroupBy(v => (v.FamilyId, v.Month))
                .Select(g => g.OrderBy(v => v.DateOfBirth ?? DateOnly.MaxValue).ThenBy(v => v.AdmissionNo).ToList())
                // Picked vouchers: print their family. Batch (class/section) printing: only with the eldest child's batch, so no family prints twice.
                .Where(g => request.VoucherIds is { Count: > 0 } ? g.Any(v => selectedIds.Contains(v.Id)) : selectedIds.Contains(g[0].Id))
                .OrderBy(g => g[0].SortKey)
                .Select(g => g.Count == 1 ? Copy(g[0], settings) : FamilyCopy(g, settings))
                .ToList();
        }
        else copies = selected.OrderBy(v => v.SortKey).Select(v => Copy(v, settings)).ToList();

        if (copies.Count == 0) throw new BusinessRuleException("No vouchers match. Generate them first.");
        var fineNote = settings.LateFineKind switch
        {
            LateFineKind.Fixed => $"Late fine {Money.Format(settings.LateFineAmount)} after the due date.",
            LateFineKind.PerDay => $"Late fine {Money.Format(settings.LateFineAmount)} per day after the due date" +
                                   (settings.LateFineCap > 0 ? $" (maximum {Money.Format(settings.LateFineCap)})." : "."),
            _ => null,
        };
        return pdf.FeeVouchers(new VouchersPrintData(PrintHelpers.Header(school, paths), settings.BankName, settings.AccountTitle,
            settings.AccountNo, settings.VoucherNote, fineNote, copies,
            settings.LateFineKind == LateFineKind.PerDay ? "Payable after due date (max)" : "Payable after due date"));
    }

    private sealed record PrintVoucher(
        Guid Id, string VoucherNo, Guid StudentId, Guid FamilyId, string FamilyCode, string StudentName, string FatherName, string AdmissionNo,
        DateOnly? DateOfBirth, string ClassLabel, string SortKey, DateOnly Month, DateOnly IssueDate, DateOnly DueDate,
        List<(VoucherPrintLine Line, VoucherLineKind Kind)> Lines, decimal CurrentDue, decimal Arrears, bool HasFine);

    private static async Task<List<PrintVoucher>> LoadAsync(IAppDbContext db, IQueryable<FeeVoucher> q, CancellationToken ct)
    {
        var vouchers = await q.Select(v => new
        {
            v.Id, v.VoucherNo, v.StudentId, v.Student!.FamilyId, FamilyCode = v.Student.Family!.Code, v.Student.FullName, v.Student.FatherName,
            v.Student.AdmissionNo, v.Student.DateOfBirth, ClassName = v.Section!.Class!.Name, SectionName = v.Section.Name,
            ClassOrder = v.Section.Class.DisplayOrder, v.Month, v.IssueDate, v.DueDate,
            Roll = v.Student.Enrollments.Where(e => e.SessionId == v.SessionId).Select(e => e.RollNo).FirstOrDefault(),
        }).ToListAsync(ct);
        var voucherIds = vouchers.Select(v => v.Id).ToList();
        var rawLines = await db.FeeVoucherLines.AsNoTracking().Where(l => voucherIds.Contains(l.VoucherId)).OrderBy(l => l.SortOrder).ToListAsync(ct);
        var balances = await FeeQueries.LinesAsync(db, vouchers.Select(v => v.StudentId).Distinct().ToList(), ct);

        return vouchers.Select(v =>
        {
            var own = balances.Where(b => b.VoucherId == v.Id).ToList();
            var arrears = balances.Where(b => b.StudentId == v.StudentId && b.Month < v.Month).Sum(b => b.Balance);
            var roll = int.TryParse(v.Roll, out var r) ? r : 9999;
            return new PrintVoucher(v.Id, v.VoucherNo, v.StudentId, v.FamilyId, v.FamilyCode, v.FullName, v.FatherName, v.AdmissionNo, v.DateOfBirth,
                FeeQueries.ClassLabel(v.ClassName, v.SectionName), $"{v.Month:yyyyMM}|{v.ClassOrder:000}|{v.SectionName}|{roll:0000}|{v.FullName}",
                v.Month, v.IssueDate, v.DueDate,
                rawLines.Where(l => l.VoucherId == v.Id).Select(l => (new VoucherPrintLine(l.Description, l.Amount, l.Discount, l.Net), l.Kind)).ToList(),
                own.Sum(b => b.Balance), Math.Max(0, arrears), own.Any(b => b.Kind == VoucherLineKind.Fine));
        }).ToList();
    }

    private static VoucherCopyData Copy(PrintVoucher v, FeeSettings s) => new(
        v.VoucherNo, null, v.StudentName, v.FatherName, v.AdmissionNo, v.ClassLabel, v.FamilyCode, FeeLabels.Month(v.Month),
        v.IssueDate, v.DueDate, v.Lines.Select(l => l.Line).ToList(), v.CurrentDue, v.Arrears,
        v.HasFine ? 0 : FeeCalculator.PrintedFine(s), null, v.CurrentDue + v.Arrears <= 0);

    private static VoucherCopyData FamilyCopy(List<PrintVoucher> g, FeeSettings s)
    {
        var first = g[0];
        var lines = g.SelectMany(v => v.Lines.Select(l => l.Line with { Description = $"{FirstName(v.StudentName)}: {l.Line.Description}" })).ToList();
        var due = g.Sum(v => v.CurrentDue);
        var arrears = g.Sum(v => v.Arrears);
        var fine = g.Count(v => !v.HasFine && v.CurrentDue + v.Arrears > 0) * FeeCalculator.PrintedFine(s);
        return new VoucherCopyData(first.VoucherNo, "Family voucher", string.Join(", ", g.Select(v => FirstName(v.StudentName))), first.FatherName,
            string.Join(", ", g.Select(v => v.AdmissionNo)), string.Join(", ", g.Select(v => v.ClassLabel).Distinct()), first.FamilyCode,
            FeeLabels.Month(first.Month), first.IssueDate, first.DueDate, lines, due, arrears, fine,
            string.Join(", ", g.Select(v => v.VoucherNo)), due + arrears <= 0);
    }

    private static string FirstName(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;

    public async Task<byte[]> ReceiptAsync(Guid paymentId, bool thermal, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.View);
        await using var db = dbFactory.Create();
        var row = (await FeeCollectionService.PaymentRowsAsync(db, db.Payments.Where(p => p.Id == paymentId), ct)).FirstOrDefault()
                  ?? throw new NotFoundException("Payment");
        var p = await db.Payments.AsNoTracking().Where(x => x.Id == paymentId)
            .Select(x => new { x.Student!.FatherName, x.FamilyId }).FirstAsync(ct);
        var allocations = await db.PaymentAllocations.AsNoTracking().Where(a => a.PaymentId == paymentId)
            .Select(a => new { a.Amount, a.VoucherLine!.Voucher!.VoucherNo, a.VoucherLine.Voucher.Month, a.VoucherLine.Voucher.Student!.FullName, a.VoucherLine.Kind })
            .ToListAsync(ct);
        var lines = allocations.GroupBy(a => (a.VoucherNo, a.Month, a.FullName)).OrderBy(g => g.Key.Month)
            .Select(g => new ReceiptLine(
                $"{FeeLabels.Month(g.Key.Month)} · {g.Key.VoucherNo}{(p.FamilyId is null ? "" : $" · {FirstName(g.Key.FullName)}")}" +
                (g.Any(a => a.Kind == VoucherLineKind.Fine) ? " (incl. fine)" : ""), g.Sum(a => a.Amount)))
            .ToList();
        var memberIds = p.FamilyId is null ? [row.StudentId]
            : await db.Students.Where(s => s.FamilyId == p.FamilyId).Select(s => s.Id).ToListAsync(ct);
        var balance = (await FeeQueries.LinesAsync(db, memberIds, ct)).Sum(l => l.Balance);

        return pdf.Receipt(new ReceiptData(PrintHelpers.Header(school, paths), row.ReceiptNo, row.Date, row.StudentName, p.FatherName, row.AdmissionNo,
            row.ClassLabel, row.IsFamily, FeeLabels.Method(row.Method), row.Reference, row.Amount, lines, balance, row.ReceivedBy,
            row.IsReversed, row.ReversalReason), thermal);
    }
}
