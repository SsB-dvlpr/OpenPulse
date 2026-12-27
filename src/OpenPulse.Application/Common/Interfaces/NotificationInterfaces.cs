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
/// Implementations can route committed events to owner-scoped providers with fault isolation.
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
