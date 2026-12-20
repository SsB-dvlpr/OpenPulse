namespace OpenPulse.Api.Middleware;

/// <summary>
/// Emits defensive HTTP security headers on every API response to mitigate MIME sniffing,
/// clickjacking, referrer leakage, and unwanted browser capability access.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    private const string PermissionsPolicyValue =
        "accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), payment=(), usb=()";

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.TryAdd("X-Content-Type-Options", "nosniff");
            headers.TryAdd("X-Frame-Options", "DENY");
            headers.TryAdd("Referrer-Policy", "no-referrer");
            headers.TryAdd("Permissions-Policy", PermissionsPolicyValue);
            return Task.CompletedTask;
        });

        return next(context);
    }
}
