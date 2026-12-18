using Microsoft.AspNetCore.Mvc;
using SchoolMS.Application.Attendance;
using SchoolMS.Application.Security;

namespace SchoolMS.Web.Infrastructure;

public static class AttendanceEndpoints
{
    public static IEndpointRouteBuilder MapAttendanceEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/attendance").RequireAuthorization(Permissions.Attendance.Reports);

        // ?sectionId=…&month=2026-12
        g.MapGet("/register.pdf", (AttendanceReportService reports, [FromQuery] Guid sectionId, [FromQuery] string? month, CancellationToken ct) =>
        {
            var m = DateOnly.TryParseExact((month ?? "") + "-01", "yyyy-MM-dd", out var d) ? d : DateOnly.FromDateTime(DateTime.Today);
            return StudentEndpoints.Pdf(() => reports.RegisterPdfAsync(sectionId, m, ct), "attendance register");
        });
        return app;
    }
}
