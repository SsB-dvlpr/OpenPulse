using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Domain.Entities;
using OpenPulse.Domain.Enums;

namespace OpenPulse.Infrastructure.Notifications;

public enum IncidentNotificationEvent
{
    Opened,
    Resolved
}

/// <summary>Provider contract for one channel belonging to the incident owner.</summary>
public interface INotificationChannelSender
{
    NotificationChannelType ChannelType { get; }

    Task SendAsync(
        NotificationChannel channel,
        IncidentNotificationEvent notificationEvent,
        IncidentNotificationPayload payload,
        CancellationToken cancellationToken);
}
