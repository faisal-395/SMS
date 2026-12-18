using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SchoolMS.Application.Abstractions;
using SchoolMS.Infrastructure.Identity;

namespace SchoolMS.Web.Infrastructure;

public static class WebServiceExtensions
{
    public static IServiceCollection AddWebServices(this IServiceCollection services)
    {
        services.AddScoped<UiHelper>();
        return services;
    }

    public static IEndpointRouteBuilder MapAppEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/account/logout", async (SignInManager<ApplicationUser> signIn, [FromForm] string? returnUrl) =>
        {
            await signIn.SignOutAsync();
            return TypedResults.LocalRedirect("/account/login");
        });

        // School logo (used on the top bar and on printed documents).
        app.MapGet("/files/logo", (ICurrentSchool school, StoragePaths paths) =>
        {
            var file = paths.ResolveUpload(school.School?.LogoPath);
            return file is not null && File.Exists(file)
                ? Results.File(file, ContentType(file))
                : Results.NotFound();
        }).AllowAnonymous();

        app.MapGet("/health", () => Results.Ok("ok")).AllowAnonymous();

        app.MapGet("/admin/backups/{name}", (string name, SchoolMS.Application.Backup.BackupService backups) =>
            backups.DownloadPath(name) is { } path
                ? Results.File(path, "application/octet-stream", name, enableRangeProcessing: true)
                : Results.NotFound())
            .RequireAuthorization(SchoolMS.Application.Security.Permissions.Admin.Backup);
        return app;
    }

    public static string ContentType(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".pdf" => "application/pdf",
        _ => "application/octet-stream",
    };
}
