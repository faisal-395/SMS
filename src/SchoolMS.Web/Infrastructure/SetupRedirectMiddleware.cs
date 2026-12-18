using SchoolMS.Application.Setup;

namespace SchoolMS.Web.Infrastructure;

/// <summary>Sends every page request to /setup until the first-run wizard has created the school and admin.</summary>
public sealed class SetupRedirectMiddleware(RequestDelegate next)
{
    private static volatile bool _setupDone;

    public static void MarkDone() => _setupDone = true;

    public async Task InvokeAsync(HttpContext context, SetupService setup)
    {
        if (!_setupDone && IsPageRequest(context.Request.Path))
        {
            if (await setup.IsSetupRequiredAsync(context.RequestAborted))
            {
                if (!context.Request.Path.StartsWithSegments("/setup"))
                {
                    context.Response.Redirect("/setup");
                    return;
                }
            }
            else
            {
                _setupDone = true;
            }
        }
        await next(context);
    }

    private static bool IsPageRequest(PathString path) =>
        !path.StartsWithSegments("/_framework") && !path.StartsWithSegments("/_blazor") &&
        !path.StartsWithSegments("/_content") && !path.StartsWithSegments("/health") &&
        !Path.HasExtension(path.Value);
}
