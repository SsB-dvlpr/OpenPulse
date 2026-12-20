namespace OpenPulse.Api.Configuration;

/// <summary>
/// Options-driven ASP.NET Core rate limiting configuration protecting authentication
/// and general API endpoints against brute-force, credential stuffing, and request floods.
/// </summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";
    public const string AuthStrictPolicy = "auth-strict";
    public const string ApiGeneralPolicy = "api-general";

    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Strict per-IP limit for /api/auth/login, /api/auth/register, and /api/auth/refresh.
    /// </summary>
    public int AuthPermitLimit { get; set; } = 10;

    public int AuthWindowSeconds { get; set; } = 60;

    /// <summary>
    /// Per-user (or fallback per-IP) limit for general authenticated API endpoints.
    /// </summary>
    public int ApiPermitLimit { get; set; } = 120;

    public int ApiWindowSeconds { get; set; } = 60;
}
