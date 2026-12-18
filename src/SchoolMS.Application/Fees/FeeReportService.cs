using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Fees;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Fees;

/// <summary>Collection, defaulters, ledger and monthly summary reports.</summary>
public sealed class FeeReportService(IAppDbContextFactory dbFactory, ICurrentUser user, IExcelService excel, IClock clock)
{
    public async Task<CollectionReport> CollectionAsync(CollectionFilter f, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Reports);
        await using var db = dbFactory.Create();
        var q = db.Payments.Where(p => p.Date >= f.From && p.Date <= f.To);
        if (f.ReceivedBy.Clean() is { } by) q = q.Where(p => p.CreatedBy == by);
        if (f.Method is { } m) q = q.Where(p => p.Method == m);
        if (!f.IncludeReversed) q = q.Where(p => !p.IsReversed);
        var rows = await FeeCollectionService.PaymentRowsAsync(db, q.OrderBy(p => p.Date).ThenBy(p => p.ReceiptNo), ct);
        var valid = rows.Where(r => !r.IsReversed).ToList();
        return new CollectionReport(rows,
            valid.GroupBy(r => FeeLabels.Method(r.Method)).Select(g => (g.Key, g.Sum(r => r.Amount), g.Count())).OrderByDescending(x => x.Item2).ToList(),
            valid.GroupBy(r => r.ReceivedBy ?? "—").Select(g => (g.Key, g.Sum(r => r.Amount), g.Count())).OrderByDescending(x => x.Item2).ToList());
    }

    public async Task<IReadOnlyList<string>> CollectorsAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.Payments.Where(p => p.CreatedBy != null).Select(p => p.CreatedBy!).Distinct().OrderBy(x => x).ToListAsync(ct);
    }

    public async Task<byte[]> CollectionExcelAsync(CollectionFilter f, CancellationToken ct = default)
    {
        var r = await CollectionAsync(f, ct);
        return excel.Write(new ExcelSheet("Collection",
            ["Receipt", "Date", "Adm. no", "Student", "Class", "Method", "Reference", "Amount", "Received by", "Reversed"],
            r.Rows.Select(x => (IReadOnlyList<object?>)[x.ReceiptNo, x.Date, x.AdmissionNo, x.StudentName, x.ClassLabel, FeeLabels.Method(x.Method),
                x.Reference, x.Amount, x.ReceivedBy, x.IsReversed ? "Yes: " + x.ReversalReason : ""]),
            Title: $"Fee collection {f.From:dd-MMM-yyyy} to {f.To:dd-MMM-yyyy}"));
    }

    /// <summary>Students with overdue vouchers (due date passed, balance unpaid).</summary>
    public async Task<IReadOnlyList<DefaulterRow>> DefaultersAsync(DefaulterFilter f, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Reports);
        var today = clock.Today;
        await using var db = dbFactory.Create();
        var sessionId = await db.AcademicSessions.Where(s => s.IsActive).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);

        var vouchers = db.FeeVouchers.Where(v => v.Status != VoucherStatus.Paid);
        var totals = await FeeQueries.VoucherTotalsAsync(db, vouchers, ct);
        var info = await vouchers.Select(v => new { v.Id, v.StudentId, v.DueDate }).ToListAsync(ct);
        var perStudent = info.Select(v => new { v.StudentId, v.DueDate, Balance = totals.GetValueOrDefault(v.Id)?.Balance ?? 0 })
            .Where(v => v.Balance > 0)
            .GroupBy(v => v.StudentId)
            .Select(g => new
            {
                StudentId = g.Key,
                Overdue = g.Where(v => v.DueDate < today).ToList(),
                Outstanding = g.Sum(v => v.Balance),
            })
            .Where(x => x.Overdue.Count >= Math.Max(1, f.MinMonths))
            .ToDictionary(x => x.StudentId);

        var ids = perStudent.Keys.ToList();
        var sq = db.Students.AsNoTracking().Where(s => ids.Contains(s.Id));
        if (f.SectionId is { } sec) sq = sq.Where(s => s.Enrollments.Any(e => e.SessionId == sessionId && e.SectionId == sec));
        else if (f.ClassId is { } cls) sq = sq.Where(s => s.Enrollments.Any(e => e.SessionId == sessionId && e.Section!.ClassId == cls));
        var students = await sq.Select(s => new
        {
            s.Id, s.AdmissionNo, s.FullName, s.FatherName, s.Guardian!.Mobile,
            Enr = s.Enrollments.Where(e => e.SessionId == sessionId).Select(e => new { e.Section!.Class!.DisplayOrder, Label = e.Section.Class.Name + " - " + e.Section.Name }).FirstOrDefault(),
        }).ToListAsync(ct);

        return students
            .OrderBy(s => s.Enr?.DisplayOrder ?? 999).ThenBy(s => s.Enr?.Label).ThenBy(s => s.FullName)
            .Select(s =>
            {
                var d = perStudent[s.Id];
                return new DefaulterRow(s.Id, s.AdmissionNo, s.FullName, s.FatherName, s.Enr?.Label, s.Mobile,
                    d.Overdue.Count, d.Overdue.Min(v => v.DueDate), d.Outstanding);
            }).ToList();
    }

    public async Task<byte[]> DefaultersExcelAsync(DefaulterFilter f, CancellationToken ct = default)
    {
        var rows = await DefaultersAsync(f, ct);
        return excel.Write(new ExcelSheet("Defaulters",
            ["Adm. no", "Student", "Father", "Class", "Guardian mobile", "Months overdue", "Oldest due date", "Outstanding"],
            rows.Select(r => (IReadOnlyList<object?>)[r.AdmissionNo, r.Name, r.FatherName, r.ClassLabel, r.GuardianMobile, r.MonthsOverdue, r.OldestDue, r.Outstanding]),
            Title: $"Fee defaulters as of {clock.Today:dd-MMM-yyyy}"));
    }

    /// <summary>All vouchers (debits) and payments (credits) of a student with a running balance.</summary>
    public async Task<IReadOnlyList<LedgerEntry>> LedgerAsync(Guid studentId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.View);
        await using var db = dbFactory.Create();
        var vouchers = await db.FeeVouchers.AsNoTracking().Where(v => v.StudentId == studentId)
            .Select(v => new { v.VoucherNo, v.Month, v.IssueDate, Lines = v.Lines.Where(l => !l.IsDeleted).Select(l => new
            {
                l.Kind, l.Net, l.CreatedAt,
                // A fine is added when it is collected, so it belongs on the date of the payment that settled it.
                PaidOn = db.PaymentAllocations.Where(a => a.VoucherLineId == l.Id).Select(a => (DateOnly?)a.Payment!.Date).Min(),
            }).ToList() })
            .ToListAsync(ct);
        var payments = await db.PaymentAllocations.AsNoTracking().Where(a => a.VoucherLine!.Voucher!.StudentId == studentId)
            .GroupBy(a => new { a.PaymentId, a.Payment!.ReceiptNo, a.Payment.Date, a.Payment.Method, a.Payment.IsReversed, a.Payment.ReversedAt, a.Payment.ReversalReason, a.Payment.CreatedAt })
            .Select(g => new { g.Key, Amount = g.Sum(a => a.Amount) })
            .ToListAsync(ct);

        var items = new List<(DateOnly Date, DateTime Order, string Text, string? Ref, decimal Debit, decimal Credit)>();
        foreach (var v in vouchers)
        {
            var fees = v.Lines.Where(l => l.Kind != VoucherLineKind.Fine).Sum(l => l.Net);
            // A voucher counts from its issue date, or from the first of its month if it was issued later.
            var billed = v.IssueDate < v.Month ? v.IssueDate : v.Month;
            items.Add((billed, billed.ToDateTime(TimeOnly.MinValue), $"Fee voucher {FeeLabels.Month(v.Month)}", v.VoucherNo, fees, 0));
            foreach (var fine in v.Lines.Where(l => l.Kind == VoucherLineKind.Fine))
                items.Add((fine.PaidOn ?? DateOnly.FromDateTime(clock.ToLocal(fine.CreatedAt)), DateTime.MinValue, $"Late fine {FeeLabels.Month(v.Month)}", v.VoucherNo, fine.Net, 0));
        }
        foreach (var p in payments)
        {
            items.Add((p.Key.Date, p.Key.CreatedAt, $"Payment ({FeeLabels.Method(p.Key.Method)})", p.Key.ReceiptNo, 0, p.Amount));
            if (p.Key.IsReversed && p.Key.ReversedAt is { } at)
                items.Add((DateOnly.FromDateTime(clock.ToLocal(at)), at, $"Reversal: {p.Key.ReversalReason}", p.Key.ReceiptNo, p.Amount, 0));
        }

        var balance = 0m;
        return items.OrderBy(i => i.Date).ThenBy(i => i.Order).Select(i =>
        {
            balance += i.Debit - i.Credit;
            return new LedgerEntry(i.Date, i.Text, i.Ref, i.Debit, i.Credit, balance);
        }).ToList();
    }

    /// <summary>Billed vs collected vs outstanding for a month's vouchers, by class.</summary>
    public async Task<IReadOnlyList<SummaryRow>> MonthlySummaryAsync(DateOnly month, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Reports);
        var m = FeeCalculator.MonthStart(month);
        await using var db = dbFactory.Create();
        var vouchers = db.FeeVouchers.Where(v => v.Month == m);
        var totals = await FeeQueries.VoucherTotalsAsync(db, vouchers, ct);
        var info = await vouchers.Select(v => new { v.Id, v.Section!.ClassId, ClassName = v.Section.Class!.Name, Order = v.Section.Class.DisplayOrder }).ToListAsync(ct);
        return info.GroupBy(v => new { v.ClassId, v.ClassName, v.Order }).OrderBy(g => g.Key.Order)
            .Select(g => new SummaryRow(g.Key.ClassId, g.Key.ClassName, g.Count(),
                g.Sum(v => totals.GetValueOrDefault(v.Id)?.Net ?? 0), g.Sum(v => totals.GetValueOrDefault(v.Id)?.Paid ?? 0)))
            .ToList();
    }

    public async Task<byte[]> MonthlySummaryExcelAsync(DateOnly month, CancellationToken ct = default)
    {
        var rows = await MonthlySummaryAsync(month, ct);
        return excel.Write(new ExcelSheet("Summary",
            ["Class", "Vouchers", "Billed", "Collected", "Outstanding", "Recovery %"],
            rows.Select(r => (IReadOnlyList<object?>)[r.ClassName, r.Vouchers, r.Billed, r.Collected, r.Outstanding,
                r.Billed == 0 ? null : Math.Round(100m * r.Collected / r.Billed, 1)])
                .Append([ "Total", rows.Sum(r => r.Vouchers), rows.Sum(r => r.Billed), rows.Sum(r => r.Collected), rows.Sum(r => r.Outstanding), null ]),
            Title: $"Monthly fee summary {month:MMMM yyyy}"));
    }

    /// <summary>Headline numbers for the dashboard and the fee screens.</summary>
    public async Task<(decimal CollectedToday, decimal CollectedThisMonth, decimal Outstanding, int Defaulters)> SnapshotAsync(CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.View);
        var today = clock.Today;
        var monthStart = FeeCalculator.MonthStart(today);
        await using var db = dbFactory.Create();
        var paid = db.Payments.Where(p => !p.IsReversed);
        var todaySum = await paid.Where(p => p.Date == today).SumAsync(p => (decimal?)p.Amount, ct) ?? 0;
        var monthSum = await paid.Where(p => p.Date >= monthStart && p.Date <= today).SumAsync(p => (decimal?)p.Amount, ct) ?? 0;
        var unpaid = db.FeeVouchers.Where(v => v.Status != VoucherStatus.Paid && v.Student!.Status == StudentStatus.Active);
        var totals = await FeeQueries.VoucherTotalsAsync(db, unpaid, ct);
        var overdueStudents = await unpaid.Where(v => v.DueDate < today).Select(v => new { v.Id, v.StudentId }).ToListAsync(ct);
        var defaulters = overdueStudents.Where(v => (totals.GetValueOrDefault(v.Id)?.Balance ?? 0) > 0).Select(v => v.StudentId).Distinct().Count();
        return (todaySum, monthSum, totals.Values.Sum(t => t.Balance), defaulters);
    }
}
