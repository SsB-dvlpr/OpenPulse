using Microsoft.Extensions.Logging;
using OpenPulse.Application.Common.Interfaces;

namespace OpenPulse.Infrastructure.Notifications;

/// <summary>
/// Default v2.0.0 no-op notification dispatcher that records structured audit logs
/// without performing external 3rd-party HTTP/SMTP calls.
/// </summary>
public sealed class LoggingNotificationDispatcher(
    ILogger<LoggingNotificationDispatcher> logger) : INotificationDispatcher
{
    public Task NotifyIncidentOpenedAsync(
        IncidentNotificationPayload payload,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "Incident OPENED notification boundary triggered: IncidentId={IncidentId}, MonitorId={MonitorId}, UserId={UserId}, Monitor={MonitorName}, FailureCount={FailureCount}, StartedAt={StartedAt:O}, Error={InitialError}",
            payload.IncidentId,
            payload.MonitorId,
            payload.UserId,
            payload.MonitorName,
            payload.FailureCount,
            payload.StartedAt,
            payload.InitialError);

        return Task.CompletedTask;
    }

    public Task NotifyIncidentResolvedAsync(
        IncidentNotificationPayload payload,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "Incident RESOLVED notification boundary triggered: IncidentId={IncidentId}, MonitorId={MonitorId}, UserId={UserId}, Monitor={MonitorName}, StartedAt={StartedAt:O}, ResolvedAt={ResolvedAt:O}",
            payload.IncidentId,
            payload.MonitorId,
            payload.UserId,
            payload.MonitorName,
            payload.StartedAt,
            payload.ResolvedAt);

        return Task.CompletedTask;
    }
}
