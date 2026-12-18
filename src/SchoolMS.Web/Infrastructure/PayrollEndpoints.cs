using Microsoft.AspNetCore.Mvc;
using SchoolMS.Application.Common;
using SchoolMS.Application.Payroll;
using SchoolMS.Application.Security;

namespace SchoolMS.Web.Infrastructure;

public static class PayrollEndpoints
{
    public static IEndpointRouteBuilder MapPayrollEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/payroll").RequireAuthorization(Permissions.Payroll.Manage);

        // ?ids=a,b  or  ?month=2026-11
        g.MapGet("/slips.pdf", (PayrollService payroll, [FromQuery] string? ids, [FromQuery] string? month, CancellationToken ct) =>
        {
            var list = ids?.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => Guid.TryParse(x, out var id) ? id : Guid.Empty)
                .Where(x => x != Guid.Empty).ToList();
            return StudentEndpoints.Pdf(() => payroll.SlipsPdfAsync(list, ParseMonth(month), ct), "salary slips");
        });

        g.MapGet("/sheet.pdf", (PayrollService payroll, [FromQuery] string? month, CancellationToken ct) =>
            StudentEndpoints.Pdf(() => payroll.SheetPdfAsync(ParseMonth(month) ?? DateOnly.FromDateTime(DateTime.Today), ct), "salary sheet"));

        g.MapGet("/sheet.xlsx", async (PayrollService payroll, [FromQuery] string? month, CancellationToken ct) =>
        {
            var m = ParseMonth(month) ?? DateOnly.FromDateTime(DateTime.Today);
            try
            {
                return Results.File(await payroll.SheetExcelAsync(m, ct), StudentEndpoints.ExcelType, $"salary-sheet-{m:yyyy-MM}.xlsx");
            }
            catch (BusinessRuleException ex)
            {
                return Results.Problem(ex.Message, statusCode: 400);
            }
        });
        return app;
    }

    private static DateOnly? ParseMonth(string? month) =>
        DateOnly.TryParseExact((month ?? "") + "-01", "yyyy-MM-dd", out var d) ? d : null;
}
