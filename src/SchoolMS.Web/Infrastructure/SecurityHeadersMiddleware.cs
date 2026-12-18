namespace SchoolMS.Web.Infrastructure;

/// <summary>Basic browser hardening headers. Everything is served from this PC, so no CDN exceptions are needed.</summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        var h = context.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "SAMEORIGIN";
        h["Referrer-Policy"] = "same-origin";
        h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        return next(context);
    }
}

/// <summary>Start-up security warnings, shown to admins on the dashboard.</summary>
public sealed class SecurityWarnings
{
    public IReadOnlyList<string> Items { get; set; } = [];
}
