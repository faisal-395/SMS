using Microsoft.AspNetCore.Mvc;
using SchoolMS.Application.Fees;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Fees;

namespace SchoolMS.Web.Infrastructure;

/// <summary>Voucher and receipt PDFs and fee report exports.</summary>
public static class FeeEndpoints
{
    public static IEndpointRouteBuilder MapFeeEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/fees").RequireAuthorization(Permissions.Fees.View);

        // ?month=2026-12 [&classId= | &sectionId=]  or  ?ids=guid,guid
        g.MapGet("/vouchers.pdf", (FeePrintService print, [FromQuery] string? month, [FromQuery] Guid? classId, [FromQuery] Guid? sectionId,
            [FromQuery] string? ids, CancellationToken ct) =>
        {
            var list = ids?.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList();
            DateOnly? m = DateOnly.TryParseExact((month ?? "") + "-01", "yyyy-MM-dd", out var d) ? d : null;
            return StudentEndpoints.Pdf(() => print.VouchersAsync(new VoucherPrintRequest(m, classId, sectionId, list), ct), "fee vouchers");
        });

        g.MapGet("/receipts/{id:guid}.pdf", (Guid id, FeePrintService print, [FromQuery] bool? thermal, CancellationToken ct) =>
            StudentEndpoints.Pdf(() => print.ReceiptAsync(id, thermal == true, ct), "receipt"));

        var reports = g.MapGroup("/reports").RequireAuthorization(Permissions.Fees.Reports);
        reports.MapGet("/defaulters.xlsx", async (FeeReportService r, [FromQuery] Guid? classId, [FromQuery] Guid? sectionId, [FromQuery] int? minMonths, CancellationToken ct) =>
            Results.File(await r.DefaultersExcelAsync(new DefaulterFilter(classId, sectionId, minMonths ?? 1), ct), StudentEndpoints.ExcelType, "fee-defaulters.xlsx"));

        reports.MapGet("/collection.xlsx", async (FeeReportService r, [FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] string? by,
            [FromQuery] string? method, CancellationToken ct) =>
        {
            PaymentMethod? m = Enum.TryParse<PaymentMethod>(method, out var pm) ? pm : null;
            return Results.File(await r.CollectionExcelAsync(new CollectionFilter(from, to, by, m), ct), StudentEndpoints.ExcelType,
                $"fee-collection-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx");
        });

        reports.MapGet("/summary.xlsx", async (FeeReportService r, [FromQuery] string? month, CancellationToken ct) =>
        {
            var m = AttendanceEndpoints.ParseMonth(month);
            return Results.File(await r.MonthlySummaryExcelAsync(m, ct), StudentEndpoints.ExcelType, $"fee-summary-{m:yyyy-MM}.xlsx");
        });

        return app;
    }
}
