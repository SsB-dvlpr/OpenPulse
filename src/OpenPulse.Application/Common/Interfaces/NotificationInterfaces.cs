namespace OpenPulse.Application.Common.Interfaces;

/// <summary>
/// Immutable event payload passed to notification providers when an incident opens or resolves.
/// </summary>
public sealed record IncidentNotificationPayload(
    Guid IncidentId,
    Guid MonitorId,
    Guid UserId,
    string MonitorName,
    string MonitorUrl,
    int FailureCount,
    string? InitialError,
    DateTimeOffset StartedAt,
    DateTimeOffset? ResolvedAt);

/// <summary>
/// Extensibility boundary for incident notifications (Open/Closed Principle).
/// v2.0.0 uses a fault-isolated structured logging dispatcher; v2.1+ plugs in Email/Discord/Telegram/Webhook providers via DI.
/// </summary>
public interface INotificationDispatcher
{
    Task NotifyIncidentOpenedAsync(
        IncidentNotificationPayload payload,
        CancellationToken cancellationToken = default);

    Task NotifyIncidentResolvedAsync(
        IncidentNotificationPayload payload,
        CancellationToken cancellationToken = default);
}
