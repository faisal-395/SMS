using Microsoft.AspNetCore.Mvc;
using SchoolMS.Application.Security;
using SchoolMS.Application.Students;
using SchoolMS.Domain.Students;

namespace SchoolMS.Web.Infrastructure;

/// <summary>File and PDF endpoints for students. PDFs open inline so the browser can print them.</summary>
public static class StudentEndpoints
{
    public static IEndpointRouteBuilder MapStudentEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/students").RequireAuthorization(Permissions.Students.View);

        g.MapGet("/{id:guid}/photo", async (Guid id, StudentService students, CancellationToken ct) =>
        {
            var file = await students.GetPhotoFileAsync(id, ct);
            return file is not null && File.Exists(file) ? Results.File(file, WebServiceExtensions.ContentType(file)) : Results.NotFound();
        });

        g.MapGet("/documents/{id:guid}", async (Guid id, StudentDocumentService docs, CancellationToken ct) =>
        {
            var file = await docs.GetFileAsync(id, ct);
            return file is { } f ? Results.File(f.Path, f.ContentType, f.FileName) : Results.NotFound();
        });

        g.MapGet("/{id:guid}/admission-form.pdf", (Guid id, StudentPrintService print, CancellationToken ct) =>
            Pdf(() => print.AdmissionFormAsync(id, ct), "admission-form.pdf"));

        g.MapGet("/{id:guid}/slc.pdf", (Guid id, StudentPrintService print, CancellationToken ct) =>
            Pdf(() => print.SchoolLeavingCertificateAsync(id, ct), "school-leaving-certificate.pdf"));

        g.MapGet("/id-cards.pdf", (StudentPrintService print, [FromQuery] Guid? sectionId, [FromQuery] string? ids, CancellationToken ct) =>
        {
            var list = ids?.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList();
            return Pdf(() => print.IdCardsAsync(list, sectionId, ct), "id-cards.pdf");
        });

        g.MapGet("/import-template.xlsx", async (StudentImportService import, CancellationToken ct) =>
            Results.File(await import.BuildTemplateAsync(ct), ExcelType, "SchoolMS-student-import-template.xlsx"))
            .RequireAuthorization(Permissions.Students.Import);

        // Same filters as the Students page.
        g.MapGet("/export.xlsx", async (StudentImportService import, [FromQuery] Guid? classId, [FromQuery] Guid? sectionId,
            [FromQuery] StudentStatus? status, [FromQuery] string? search, CancellationToken ct) =>
            Results.File(await import.ExportAsync(new StudentFilter(null, classId, sectionId, status, search), ct), ExcelType, "students.xlsx"));

        return app;
    }

    public const string ExcelType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>Runs a PDF builder; business errors become a small readable page instead of a 500.</summary>
    public static async Task<IResult> Pdf(Func<Task<byte[]>> build, string fileName)
    {
        try
        {
            var bytes = await build();
            return Results.File(bytes, "application/pdf", fileDownloadName: null, enableRangeProcessing: false,
                lastModified: null, entityTag: null);
        }
        catch (SchoolMS.Application.Common.BusinessRuleException ex)
        {
            return Results.Content($"<html><body style='font-family:sans-serif;padding:40px'><h3>Cannot print {fileName}</h3><p>{System.Net.WebUtility.HtmlEncode(ex.Message)}</p></body></html>", "text/html");
        }
    }
}
