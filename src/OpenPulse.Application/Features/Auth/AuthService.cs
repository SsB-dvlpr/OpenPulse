using FluentValidation;
using Microsoft.EntityFrameworkCore;
using OpenPulse.Application.Common.Exceptions;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Features.Auth.DTOs;
using OpenPulse.Domain.Entities;

namespace OpenPulse.Application.Features.Auth;

public interface IAuthService
{
    Task<AuthSessionResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);
    Task<AuthSessionResult> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    Task<AuthSessionResult> RefreshAsync(string? rawRefreshToken, CancellationToken cancellationToken = default);
    Task LogoutAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<UserProfileResponse> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default);
}

public sealed class AuthService(
    IApplicationDbContext dbContext,
    IPasswordHashingService passwordHashingService,
    ITokenService tokenService,
    IValidator<RegisterRequest> registerValidator,
    IValidator<LoginRequest> loginValidator,
    TimeProvider timeProvider) : IAuthService
{
    public async Task<AuthSessionResult> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await registerValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            throw AppValidationException.FromFluentFailures(validation.Errors);
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var exists = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(user => user.Email == normalizedEmail, cancellationToken);

        if (exists)
        {
            throw new ConflictException("An account with this email address already exists.");
        }

        var utcNow = timeProvider.GetUtcNow();
        var placeholderUser = User.Create(normalizedEmail, "pending_hash", request.DisplayName, utcNow);
        var passwordHash = passwordHashingService.HashPassword(placeholderUser, request.Password);
        var user = User.Create(normalizedEmail, passwordHash, request.DisplayName, utcNow);

        var refresh = tokenService.CreateRefreshToken(utcNow);
        user.SetRefreshToken(refresh.TokenHash, refresh.ExpiresAt, utcNow);

        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync(cancellationToken);

        var accessToken = tokenService.CreateAccessToken(user);
        var response = new AuthResponse(
            accessToken.AccessToken,
            accessToken.ExpiresInSeconds,
            MapProfile(user));

        return new AuthSessionResult(response, refresh.RawToken, refresh.ExpiresAt);
    }

    public async Task<AuthSessionResult> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await loginValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            throw AppValidationException.FromFluentFailures(validation.Errors);
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await dbContext.Users
            .SingleOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);

        if (user is null || !passwordHashingService.VerifyPassword(user, request.Password))
        {
            // Generic error message prevents disclosing whether the email exists.
            throw new UnauthorizedException("Invalid email or password.");
        }

        var utcNow = timeProvider.GetUtcNow();
        var refresh = tokenService.CreateRefreshToken(utcNow);
        user.SetRefreshToken(refresh.TokenHash, refresh.ExpiresAt, utcNow);
        await dbContext.SaveChangesAsync(cancellationToken);

        var accessToken = tokenService.CreateAccessToken(user);
        var response = new AuthResponse(
            accessToken.AccessToken,
            accessToken.ExpiresInSeconds,
            MapProfile(user));

        return new AuthSessionResult(response, refresh.RawToken, refresh.ExpiresAt);
    }

    public async Task<AuthSessionResult> RefreshAsync(
        string? rawRefreshToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            throw new UnauthorizedException("Refresh token is missing or invalid.");
        }

        var utcNow = timeProvider.GetUtcNow();
        var tokenHash = tokenService.HashRefreshToken(rawRefreshToken);

        var user = await dbContext.Users
            .SingleOrDefaultAsync(
                u => u.RefreshTokenHash == tokenHash && u.RefreshTokenExpiresAt > utcNow,
                cancellationToken);

        if (user is null)
        {
            throw new UnauthorizedException("Refresh token is expired or revoked.");
        }

        // Rotate refresh token on every successful refresh.
        var nextRefresh = tokenService.CreateRefreshToken(utcNow);
        user.SetRefreshToken(nextRefresh.TokenHash, nextRefresh.ExpiresAt, utcNow);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new UnauthorizedException("Refresh token is expired or revoked.");
        }

        var accessToken = tokenService.CreateAccessToken(user);
        var response = new AuthResponse(
            accessToken.AccessToken,
            accessToken.ExpiresInSeconds,
            MapProfile(user));

        return new AuthSessionResult(response, nextRefresh.RawToken, nextRefresh.ExpiresAt);
    }

    public async Task LogoutAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            return;
        }

        user.RevokeRefreshToken(timeProvider.GetUtcNow());
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<UserProfileResponse> GetCurrentUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new UnauthorizedException("Authenticated user account was not found.");

        return MapProfile(user);
    }

    private static UserProfileResponse MapProfile(User user) =>
        new(user.Id, user.Email, user.DisplayName, user.CreatedAt);
}
