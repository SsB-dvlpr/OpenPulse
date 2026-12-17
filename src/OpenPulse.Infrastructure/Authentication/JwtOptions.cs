namespace OpenPulse.Infrastructure.Authentication;

/// <summary>
/// JWT Bearer and refresh token configuration bound from environment variables.
/// SigningKey must never be committed to source control.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int MinimumSigningKeyBytes = 32;

    public string SigningKey { get; set; } = string.Empty;
    public string Issuer { get; set; } = "OpenPulse.Api";
    public string Audience { get; set; } = "OpenPulse.Client";
    public int AccessTokenExpirationMinutes { get; set; } = 15;
    public int RefreshTokenExpirationDays { get; set; } = 7;
}
