using Microsoft.AspNetCore.Identity;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Domain.Entities;

namespace OpenPulse.Infrastructure.Authentication;

/// <summary>
/// Wraps ASP.NET Core Identity PasswordHasher (PBKDF2 with HMAC-SHA512, per-user random salt)
/// as specified in ADR-003.
/// </summary>
public sealed class PasswordHashingService : IPasswordHashingService
{
    private readonly PasswordHasher<User> _passwordHasher = new();

    public string HashPassword(User user, string password)
        => _passwordHasher.HashPassword(user, password);

    public bool VerifyPassword(User user, string providedPassword)
    {
        var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, providedPassword);
        return result is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
    }
}
