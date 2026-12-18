using Microsoft.AspNetCore.Mvc;
using SchoolMS.Application.Attendance;
using SchoolMS.Application.Payroll;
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
        g.MapGet("/register.xlsx", async (AttendanceReportService reports, [FromQuery] Guid sectionId, [FromQuery] string? month, CancellationToken ct) =>
        {
            var m = ParseMonth(month);
            return Results.File(await reports.RegisterExcelAsync(sectionId, m, ct), StudentEndpoints.ExcelType, $"attendance-register-{m:yyyy-MM}.xlsx");
        });

        g.MapGet("/percent.xlsx", async (AttendanceReportService reports, [FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] Guid? classId,
            [FromQuery] Guid? sectionId, [FromQuery] decimal? below, CancellationToken ct) =>
            Results.File(await reports.PercentagesExcelAsync(new PercentFilter(from, to, classId, sectionId, below), ct), StudentEndpoints.ExcelType,
                $"attendance-percent-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx"));

        g.MapGet("/daily.xlsx", async (AttendanceReportService reports, [FromQuery] DateOnly date, [FromQuery] Guid? classId, CancellationToken ct) =>
            Results.File(await reports.DailyExcelAsync(date, classId, ct), StudentEndpoints.ExcelType, $"absentees-{date:yyyyMMdd}.xlsx"));

        app.MapGet("/staff/attendance/register.xlsx", async (StaffAttendanceService staff, [FromQuery] string? month, CancellationToken ct) =>
        {
            var m = ParseMonth(month);
            return Results.File(await staff.RegisterExcelAsync(m, ct), StudentEndpoints.ExcelType, $"staff-register-{m:yyyy-MM}.xlsx");
        }).RequireAuthorization(Permissions.Staff.View);
        return app;
    }

    /// <summary>Parses "2026-12" to the first of the month; anything else means this month.</summary>
    public static DateOnly ParseMonth(string? month)
    {
        if (DateOnly.TryParseExact((month ?? "") + "-01", "yyyy-MM-dd", out var d)) return d;
        var today = DateOnly.FromDateTime(DateTime.Today);
        return new DateOnly(today.Year, today.Month, 1);
    }
}
