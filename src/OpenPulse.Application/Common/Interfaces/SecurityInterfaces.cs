using OpenPulse.Domain.Entities;

namespace OpenPulse.Application.Common.Interfaces;

public interface IPasswordHashingService
{
    string HashPassword(User user, string password);
    bool VerifyPassword(User user, string providedPassword);
}

public sealed record AccessTokenResult(string AccessToken, int ExpiresInSeconds);

public sealed record RefreshTokenResult(string RawToken, string TokenHash, DateTimeOffset ExpiresAt);

public interface ITokenService
{
    AccessTokenResult CreateAccessToken(User user);
    RefreshTokenResult CreateRefreshToken(DateTimeOffset utcNow);
    string HashRefreshToken(string rawToken);
}

public sealed record SsrfValidationResult(bool IsAllowed, string? Reason = null)
{
    public static SsrfValidationResult Allowed() => new(true);
    public static SsrfValidationResult Blocked(string reason) => new(false, reason);
}

public interface ISsrfUrlValidator
{
    SsrfValidationResult Validate(string url);
}
