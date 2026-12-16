using OpenPulse.Domain.Common;

namespace OpenPulse.Domain.Entities;

/// <summary>
/// Registered account owning monitors and notification channel configurations.
/// </summary>
public sealed class User
{
    private readonly List<Monitor> _monitors = [];
    private readonly List<NotificationChannel> _notificationChannels = [];

    private User()
    {
    }

    public Guid Id { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string? RefreshTokenHash { get; private set; }
    public DateTimeOffset? RefreshTokenExpiresAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<Monitor> Monitors => _monitors.AsReadOnly();
    public IReadOnlyCollection<NotificationChannel> NotificationChannels => _notificationChannels.AsReadOnly();

    public static User Create(
        string email,
        string passwordHash,
        string displayName,
        DateTimeOffset utcNow)
    {
        var normalizedEmail = NormalizeAndValidateEmail(email);
        var validatedPasswordHash = ValidateRequiredText(
            passwordHash,
            nameof(passwordHash),
            MonitoringConstraints.MaxPasswordHashLength);
        var validatedDisplayName = ValidateRequiredText(
            displayName,
            nameof(displayName),
            MonitoringConstraints.MaxDisplayNameLength);

        return new User
        {
            Id = Guid.CreateVersion7(),
            Email = normalizedEmail,
            PasswordHash = validatedPasswordHash,
            DisplayName = validatedDisplayName,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        };
    }

    public void UpdateDisplayName(string displayName, DateTimeOffset utcNow)
    {
        DisplayName = ValidateRequiredText(
            displayName,
            nameof(displayName),
            MonitoringConstraints.MaxDisplayNameLength);
        UpdatedAt = utcNow;
    }

    public void SetRefreshToken(string refreshTokenHash, DateTimeOffset expiresAt, DateTimeOffset utcNow)
    {
        var validatedHash = ValidateRequiredText(
            refreshTokenHash,
            nameof(refreshTokenHash),
            MonitoringConstraints.MaxRefreshTokenHashLength);

        if (expiresAt <= utcNow)
        {
            throw new DomainException("Refresh token expiration must be in the future.");
        }

        RefreshTokenHash = validatedHash;
        RefreshTokenExpiresAt = expiresAt;
        UpdatedAt = utcNow;
    }

    public void RevokeRefreshToken(DateTimeOffset utcNow)
    {
        RefreshTokenHash = null;
        RefreshTokenExpiresAt = null;
        UpdatedAt = utcNow;
    }

    private static string NormalizeAndValidateEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new DomainException("Email address is required.");
        }

        var normalized = email.Trim().ToLowerInvariant();
        if (normalized.Length > MonitoringConstraints.MaxEmailLength)
        {
            throw new DomainException(
                $"Email address cannot exceed {MonitoringConstraints.MaxEmailLength} characters.");
        }

        var atIndex = normalized.IndexOf('@');
        if (atIndex <= 0 || atIndex == normalized.Length - 1 || normalized.IndexOf('@', atIndex + 1) >= 0)
        {
            throw new DomainException("Email address format is invalid.");
        }

        return normalized;
    }

    private static string ValidateRequiredText(string value, string fieldName, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException($"{fieldName} is required.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new DomainException($"{fieldName} cannot exceed {maxLength} characters.");
        }

        return trimmed;
    }
}
