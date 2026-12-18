using Microsoft.AspNetCore.Mvc;
using SchoolMS.Application.Common;
using SchoolMS.Application.Exams;
using SchoolMS.Application.Security;

namespace SchoolMS.Web.Infrastructure;

public static class ExamEndpoints
{
    public static IEndpointRouteBuilder MapExamEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/exams").RequireAuthorization(Permissions.Exams.Results);

        // ?termId=…(omit for annual)&sessionId=…&sectionId=…&ids=a,b
        g.MapGet("/result-cards.pdf", (ResultService results, [FromQuery] Guid? termId, [FromQuery] Guid sessionId, [FromQuery] Guid sectionId,
            [FromQuery] string? ids, CancellationToken ct) =>
        {
            var list = ids?.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => Guid.TryParse(x, out var id) ? id : Guid.Empty)
                .Where(x => x != Guid.Empty).ToList();
            return StudentEndpoints.Pdf(() => results.ResultCardsPdfAsync(termId, sessionId, sectionId, list is { Count: > 0 } ? list : null, ct), "result cards");
        });

        g.MapGet("/gazette.xlsx", async (ResultService results, [FromQuery] Guid? termId, [FromQuery] Guid sessionId, [FromQuery] Guid sectionId, CancellationToken ct) =>
        {
            try
            {
                return Results.File(await results.GazetteExcelAsync(termId, sessionId, sectionId, ct), StudentEndpoints.ExcelType, "result-gazette.xlsx");
            }
            catch (BusinessRuleException ex)
            {
                return Results.Problem(ex.Message, statusCode: 400);
            }
        });
        return app;
    }
}
