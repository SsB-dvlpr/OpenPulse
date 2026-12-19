using Microsoft.Extensions.Logging;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Domain.Entities;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.Application.Features.Monitoring;

/// <summary>
/// Coordinates applying a check result to a monitor's incident state machine and
/// dispatching incident notifications with strict fault isolation so notification failures
/// never break check or incident persistence.
/// </summary>
public sealed class IncidentLifecycleCoordinator(
    INotificationDispatcher notificationDispatcher,
    ILogger<IncidentLifecycleCoordinator> logger)
{
    public MonitorCheckOutcome EvaluateCheck(
        DomainMonitor monitor,
        MonitorCheckExecutionResult executionResult,
        Incident? activeOpenIncident)
    {
        return monitor.RecordCheckResult(
            executionResult.StatusCode,
            executionResult.ResponseTimeMs,
            executionResult.ErrorMessage,
            executionResult.CheckedAt,
            activeOpenIncident);
    }

    public async Task DispatchNotificationsSafelyAsync(
        DomainMonitor monitor,
        MonitorCheckOutcome outcome,
        CancellationToken cancellationToken = default)
    {
        if (outcome.OpenedIncident is not null)
        {
            var payload = CreatePayload(monitor, outcome.OpenedIncident);
            try
            {
                await notificationDispatcher.NotifyIncidentOpenedAsync(payload, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Fault isolation: notification delivery errors must never fail monitoring persistence.
                logger.LogError(
                    ex,
                    "Notification dispatcher failed for opened Incident {IncidentId} on Monitor {MonitorId}.",
                    outcome.OpenedIncident.Id,
                    monitor.Id);
            }
        }

        if (outcome.ResolvedIncident is not null)
        {
            var payload = CreatePayload(monitor, outcome.ResolvedIncident);
            try
            {
                await notificationDispatcher.NotifyIncidentResolvedAsync(payload, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Notification dispatcher failed for resolved Incident {IncidentId} on Monitor {MonitorId}.",
                    outcome.ResolvedIncident.Id,
                    monitor.Id);
            }
        }
    }

    private static IncidentNotificationPayload CreatePayload(DomainMonitor monitor, Incident incident) =>
        new(
            incident.Id,
            monitor.Id,
            monitor.UserId,
            monitor.Name,
            monitor.Url,
            incident.FailureCount,
            incident.InitialError,
            incident.StartedAt,
            incident.ResolvedAt);
}
