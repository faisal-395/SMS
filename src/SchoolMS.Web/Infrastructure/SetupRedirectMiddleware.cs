using SchoolMS.Application.Setup;
using SchoolMS.Licensing;

namespace SchoolMS.Web.Infrastructure;

/// <summary>
/// Sends every page request to /setup until the first-run wizard has created the school and admin, and to
/// /activation first while there is no usable licence (setup saves data, which read-only mode would refuse).
/// </summary>
public sealed class SetupRedirectMiddleware(RequestDelegate next)
{
    private static volatile bool _setupDone;

    public static void MarkDone() => _setupDone = true;

    public async Task InvokeAsync(HttpContext context, SetupService setup, ILicenseService license)
    {
        if (!_setupDone && IsPageRequest(context.Request.Path))
        {
            if (await setup.IsSetupRequiredAsync(context.RequestAborted))
            {
                var target = license.IsReadOnly ? "/activation" : "/setup";
                if (!context.Request.Path.StartsWithSegments(target))
                {
                    context.Response.Redirect(target);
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
