using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Domain.Entities;

namespace OpenPulse.Infrastructure.Authentication;

/// <summary>
/// Issues short-lived HS256 JWT access tokens and cryptographically random refresh tokens
/// (persisted exclusively as SHA-256 hashes per ADR-003).
/// </summary>
public sealed class JwtTokenService(
    IOptions<JwtOptions> options,
    TimeProvider timeProvider) : ITokenService
{
    private readonly JwtOptions _options = options.Value;

    public AccessTokenResult CreateAccessToken(User user)
    {
        var keyBytes = Encoding.UTF8.GetBytes(_options.SigningKey);
        if (keyBytes.Length < JwtOptions.MinimumSigningKeyBytes)
        {
            throw new InvalidOperationException(
                $"JWT signing key must be at least {JwtOptions.MinimumSigningKeyBytes} bytes long.");
        }

        var utcNow = timeProvider.GetUtcNow();
        var expiresAt = utcNow.AddMinutes(_options.AccessTokenExpirationMinutes);

        var claims = new Claim[]
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(JwtRegisteredClaimNames.Iat, utcNow.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)
        };

        var signingKey = new SymmetricSecurityKey(keyBytes);
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: utcNow.UtcDateTime,
            expires: expiresAt.UtcDateTime,
            signingCredentials: credentials);

        var serialized = new JwtSecurityTokenHandler().WriteToken(token);
        return new AccessTokenResult(serialized, _options.AccessTokenExpirationMinutes * 60);
    }

    public RefreshTokenResult CreateRefreshToken(DateTimeOffset utcNow)
    {
        var rawBytes = RandomNumberGenerator.GetBytes(32);
        var rawToken = Base64UrlEncoder.Encode(rawBytes);
        var tokenHash = HashRefreshToken(rawToken);
        var expiresAt = utcNow.AddDays(_options.RefreshTokenExpirationDays);

        return new RefreshTokenResult(rawToken, tokenHash, expiresAt);
    }

    public string HashRefreshToken(string rawToken)
    {
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexStringLower(hashBytes);
    }
}
