using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Domain.Fees;

namespace SchoolMS.Application.Fees;

/// <summary>Shared balance queries. Paid amounts ignore reversed payments.</summary>
internal static class FeeQueries
{
    public sealed record Totals(decimal Net, decimal Paid)
    {
        public decimal Balance => Net - Paid;
    }

    /// <summary>Net and paid per voucher for the given vouchers.</summary>
    public static async Task<Dictionary<Guid, Totals>> VoucherTotalsAsync(IAppDbContext db, IQueryable<FeeVoucher> vouchers, CancellationToken ct)
    {
        var ids = vouchers.Select(v => v.Id);
        var net = await db.FeeVoucherLines.Where(l => ids.Contains(l.VoucherId))
            .GroupBy(l => l.VoucherId).Select(g => new { g.Key, Sum = g.Sum(l => l.Net) })
            .ToDictionaryAsync(x => x.Key, x => x.Sum, ct);
        var paid = await db.PaymentAllocations.Where(a => !a.Payment!.IsReversed && ids.Contains(a.VoucherLine!.VoucherId))
            .GroupBy(a => a.VoucherLine!.VoucherId).Select(g => new { g.Key, Sum = g.Sum(a => a.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Sum, ct);
        return net.ToDictionary(kv => kv.Key, kv => new Totals(kv.Value, paid.GetValueOrDefault(kv.Key)));
    }

    public sealed class LineInfo
    {
        public Guid LineId { get; init; }
        public Guid VoucherId { get; init; }
        public Guid StudentId { get; init; }
        public DateOnly Month { get; init; }
        public DateOnly DueDate { get; init; }
        public int SortOrder { get; init; }
        public VoucherLineKind Kind { get; init; }
        public decimal Net { get; init; }
        public decimal Paid { get; set; }
        public decimal Balance => Net - Paid;
    }

    /// <summary>All voucher lines of the students with what has been paid on each.</summary>
    public static async Task<List<LineInfo>> LinesAsync(IAppDbContext db, IReadOnlyCollection<Guid> studentIds, CancellationToken ct)
    {
        var lines = await db.FeeVoucherLines.Where(l => studentIds.Contains(l.Voucher!.StudentId))
            .Select(l => new LineInfo
            {
                LineId = l.Id, VoucherId = l.VoucherId, StudentId = l.Voucher!.StudentId, Month = l.Voucher.Month,
                DueDate = l.Voucher.DueDate, SortOrder = l.SortOrder, Kind = l.Kind, Net = l.Net,
            }).ToListAsync(ct);
        var lineIds = lines.Select(l => l.LineId).ToList();
        var paid = await db.PaymentAllocations.Where(a => !a.Payment!.IsReversed && lineIds.Contains(a.VoucherLineId))
            .GroupBy(a => a.VoucherLineId).Select(g => new { g.Key, Sum = g.Sum(a => a.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Sum, ct);
        foreach (var l in lines) l.Paid = paid.GetValueOrDefault(l.LineId);
        return lines;
    }

    /// <summary>Sets Unpaid / PartiallyPaid / Paid from the saved lines and allocations.</summary>
    public static async Task RefreshStatusAsync(IAppDbContext db, IReadOnlyCollection<Guid> voucherIds, CancellationToken ct)
    {
        if (voucherIds.Count == 0) return;
        var totals = await VoucherTotalsAsync(db, db.FeeVouchers.Where(v => voucherIds.Contains(v.Id)), ct);
        var vouchers = await db.FeeVouchers.Where(v => voucherIds.Contains(v.Id)).ToListAsync(ct);
        foreach (var v in vouchers)
        {
            var t = totals.GetValueOrDefault(v.Id) ?? new Totals(0, 0);
            v.Status = t.Paid >= t.Net ? VoucherStatus.Paid : t.Paid > 0 ? VoucherStatus.PartiallyPaid : VoucherStatus.Unpaid;
        }
    }

    public static async Task<FeeSettings> SettingsAsync(IAppDbContext db, CancellationToken ct) =>
        await db.FeeSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new FeeSettings();

    public static string ClassLabel(string? className, string? sectionName) =>
        className is null ? "" : $"{className} - {sectionName}";
}
