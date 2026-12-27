using OpenPulse.Domain.Common;
using OpenPulse.Domain.Enums;

namespace OpenPulse.Domain.Entities;

/// <summary>
/// User-owned notification channel. Provider-specific delivery is implemented in Infrastructure.
/// A channel is disabled until enabled explicitly.
/// </summary>
public sealed class NotificationChannel
{
    private NotificationChannel()
    {
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public NotificationChannelType ChannelType { get; private set; }
    public string ConfigurationJson { get; private set; } = "{}";
    public bool IsEnabled { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public User User { get; private set; } = null!;

    public static NotificationChannel Create(
        Guid userId,
        string name,
        NotificationChannelType channelType,
        string? configurationJson,
        DateTimeOffset utcNow,
        bool isEnabled = false)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("User ID is required to create a notification channel.");
        }

        var validatedName = ValidateName(name);
        if (!Enum.IsDefined(channelType))
        {
            throw new DomainException("Unsupported notification channel type.");
        }

        var normalizedJson = string.IsNullOrWhiteSpace(configurationJson)
            ? "{}"
            : configurationJson.Trim();

        return new NotificationChannel
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            Name = validatedName,
            ChannelType = channelType,
            ConfigurationJson = normalizedJson,
            IsEnabled = isEnabled,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        };
    }

    public void Enable(DateTimeOffset utcNow)
    {
        if (IsEnabled)
        {
            return;
        }

        IsEnabled = true;
        UpdatedAt = utcNow;
    }

    public void Disable(DateTimeOffset utcNow)
    {
        if (!IsEnabled)
        {
            return;
        }

        IsEnabled = false;
        UpdatedAt = utcNow;
    }

    public void UpdateConfiguration(string name, string configurationJson, DateTimeOffset utcNow)
    {
        Name = ValidateName(name);
        ConfigurationJson = string.IsNullOrWhiteSpace(configurationJson)
            ? "{}"
            : configurationJson.Trim();
        UpdatedAt = utcNow;
    }

    private static string ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("Notification channel name is required.");
        }

        var trimmed = name.Trim();
        if (trimmed.Length > MonitoringConstraints.MaxChannelNameLength)
        {
            throw new DomainException(
                $"Notification channel name cannot exceed {MonitoringConstraints.MaxChannelNameLength} characters.");
        }

        return trimmed;
    }
}
