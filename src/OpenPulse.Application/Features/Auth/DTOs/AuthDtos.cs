namespace OpenPulse.Application.Features.Auth.DTOs;

public sealed record RegisterRequest(
    string Email,
    string DisplayName,
    string Password);

public sealed record LoginRequest(
    string Email,
    string Password);

public sealed record UserProfileResponse(
    Guid Id,
    string Email,
    string DisplayName,
    DateTimeOffset CreatedAt);

public sealed record AuthResponse(
    string AccessToken,
    int ExpiresInSeconds,
    UserProfileResponse User);

public sealed record AuthSessionResult(
    AuthResponse Response,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt);
