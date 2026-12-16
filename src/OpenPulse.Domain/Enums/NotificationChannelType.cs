namespace OpenPulse.Domain.Enums;

/// <summary>
/// Provider types supported by the notification_channels foundation table.
/// </summary>
public enum NotificationChannelType
{
    Email = 1,
    Webhook = 2,
    Discord = 3,
    Telegram = 4
}
