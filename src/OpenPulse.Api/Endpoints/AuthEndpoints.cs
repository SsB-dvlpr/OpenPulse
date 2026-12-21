using OpenPulse.Api.Configuration;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Features.Auth;
using OpenPulse.Application.Features.Auth.DTOs;

namespace OpenPulse.Api.Endpoints;

public static class AuthEndpoints
{
    public const string RefreshTokenCookieName = "openpulse_refresh_token";

    public static RouteGroupBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth")
            .WithTags("Authentication");

        group.MapPost("/register", async (
            RegisterRequest request,
            IAuthService authService,
            HttpContext httpContext,
            IConfiguration configuration,
            CancellationToken cancellationToken) =>
        {
            var session = await authService.RegisterAsync(request, cancellationToken);
            SetRefreshTokenCookie(httpContext, configuration, session.RefreshToken, session.RefreshTokenExpiresAt);
            return Results.Created("/api/auth/me", session.Response);
        })
        .AllowAnonymous()
        .RequireRateLimiting(RateLimitingOptions.AuthStrictPolicy)
        .WithName("RegisterUser")
        .WithSummary("Register a new user account")
        .Produces<AuthResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/login", async (
            LoginRequest request,
            IAuthService authService,
            HttpContext httpContext,
            IConfiguration configuration,
            CancellationToken cancellationToken) =>
        {
            var session = await authService.LoginAsync(request, cancellationToken);
            SetRefreshTokenCookie(httpContext, configuration, session.RefreshToken, session.RefreshTokenExpiresAt);
            return Results.Ok(session.Response);
        })
        .AllowAnonymous()
        .RequireRateLimiting(RateLimitingOptions.AuthStrictPolicy)
        .WithName("LoginUser")
        .WithSummary("Authenticate and issue a JWT access token + HttpOnly refresh cookie")
        .Produces<AuthResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/refresh", async (
            IAuthService authService,
            HttpContext httpContext,
            IConfiguration configuration,
            CancellationToken cancellationToken) =>
        {
            var rawRefreshToken = httpContext.Request.Cookies[RefreshTokenCookieName];
            var session = await authService.RefreshAsync(rawRefreshToken, cancellationToken);
            SetRefreshTokenCookie(httpContext, configuration, session.RefreshToken, session.RefreshTokenExpiresAt);
            return Results.Ok(session.Response);
        })
        .AllowAnonymous()
        .RequireRateLimiting(RateLimitingOptions.AuthStrictPolicy)
        .WithName("RefreshSession")
        .WithSummary("Rotate HttpOnly refresh token cookie and issue a fresh JWT access token")
        .Produces<AuthResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/logout", async (
            ICurrentUserService currentUserService,
            IAuthService authService,
            HttpContext httpContext,
            IConfiguration configuration,
            CancellationToken cancellationToken) =>
        {
            var userId = currentUserService.GetRequiredUserId();
            await authService.LogoutAsync(userId, cancellationToken);
            ClearRefreshTokenCookie(httpContext, configuration);
            return Results.NoContent();
        })
        .RequireAuthorization()
        .RequireRateLimiting(RateLimitingOptions.ApiGeneralPolicy)
        .WithName("LogoutUser")
        .WithSummary("Revoke the active refresh token and clear the session cookie")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/me", async (
            ICurrentUserService currentUserService,
            IAuthService authService,
            CancellationToken cancellationToken) =>
        {
            var userId = currentUserService.GetRequiredUserId();
            var profile = await authService.GetCurrentUserAsync(userId, cancellationToken);
            return Results.Ok(profile);
        })
        .RequireAuthorization()
        .RequireRateLimiting(RateLimitingOptions.ApiGeneralPolicy)
        .WithName("GetCurrentUser")
        .WithSummary("Get the currently authenticated user's profile")
        .Produces<UserProfileResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        return group;
    }

    private static void SetRefreshTokenCookie(
        HttpContext httpContext,
        IConfiguration configuration,
        string refreshToken,
        DateTimeOffset expiresAt)
    {
        var requireHttpsCookie = configuration.GetValue<bool>("Auth:RequireHttpsCookie");
        httpContext.Response.Cookies.Append(
            RefreshTokenCookieName,
            refreshToken,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = httpContext.Request.IsHttps || requireHttpsCookie,
                SameSite = SameSiteMode.Strict,
                Path = "/api/auth",
                Expires = expiresAt
            });
    }

    private static void ClearRefreshTokenCookie(
        HttpContext httpContext,
        IConfiguration configuration)
    {
        var requireHttpsCookie = configuration.GetValue<bool>("Auth:RequireHttpsCookie");
        httpContext.Response.Cookies.Delete(
            RefreshTokenCookieName,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = httpContext.Request.IsHttps || requireHttpsCookie,
                SameSite = SameSiteMode.Strict,
                Path = "/api/auth"
            });
    }
}
