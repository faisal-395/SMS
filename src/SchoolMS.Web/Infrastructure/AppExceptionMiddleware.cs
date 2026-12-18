using SchoolMS.Application.Common;

namespace SchoolMS.Web.Infrastructure;

/// <summary>
/// Turns business exceptions thrown by file/download endpoints into proper status codes
/// (403 / 404 / 400) instead of a 500 error page. Blazor circuits handle their own errors.
/// </summary>
public sealed class AppExceptionMiddleware(RequestDelegate next, ILogger<AppExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (BusinessRuleException ex) when (!context.Response.HasStarted)
        {
            var status = ex switch
            {
                ForbiddenException => StatusCodes.Status403Forbidden,
                NotFoundException => StatusCodes.Status404NotFound,
                _ => StatusCodes.Status400BadRequest,
            };
            if (status == StatusCodes.Status403Forbidden)
                logger.LogWarning("Refused {Path} for {User}", context.Request.Path, context.User.Identity?.Name);
            context.Response.Clear();
            context.Response.StatusCode = status;
            context.Response.ContentType = "text/plain; charset=utf-8";
            await context.Response.WriteAsync(ex.Message);
        }
    }
}
