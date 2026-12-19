using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Domain.Enums;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.Application.Features.Monitoring;

public sealed record MonitoringCycleSummary(
    int ClaimedCount,
    int SucceededCount,
    int FailedCount,
    int IncidentsOpenedCount = 0,
    int IncidentsResolvedCount = 0);

public interface IMonitoringCycleRunner
{
    Task<MonitoringCycleSummary> RunOnceAsync(
        int batchSize,
        int maxConcurrency,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Coordinates a single scheduling tick: claims due active monitors atomically,
/// executes checks concurrently under a bounded SemaphoreSlim limit, persists MonitorCheck
/// and Incident transitions atomically per isolated DI scope, and dispatches notifications safely.
/// </summary>
public sealed class MonitoringCycleRunner(
    IServiceScopeFactory serviceScopeFactory,
    ILogger<MonitoringCycleRunner> logger) : IMonitoringCycleRunner
{
    public async Task<MonitoringCycleSummary> RunOnceAsync(
        int batchSize,
        int maxConcurrency,
        CancellationToken cancellationToken = default)
    {
        var effectiveBatchSize = Math.Max(1, batchSize);
        var effectiveConcurrency = Math.Max(1, maxConcurrency);

        IReadOnlyList<DomainMonitor> dueMonitors;
        await using (var claimScope = serviceScopeFactory.CreateAsyncScope())
        {
            var leaseStore = claimScope.ServiceProvider.GetRequiredService<IMonitorLeaseStore>();
            dueMonitors = await leaseStore.ClaimDueMonitorsAsync(effectiveBatchSize, cancellationToken);
        }

        if (dueMonitors.Count == 0)
        {
            return new MonitoringCycleSummary(0, 0, 0, 0, 0);
        }

        var succeeded = 0;
        var failed = 0;
        var incidentsOpened = 0;
        var incidentsResolved = 0;

        using var semaphore = new SemaphoreSlim(effectiveConcurrency, effectiveConcurrency);

        var tasks = dueMonitors.Select(async monitor =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                var checkOutcome = await ExecuteAndPersistSingleMonitorAsync(monitor, cancellationToken);
                if (checkOutcome.IsSuccess)
                {
                    Interlocked.Increment(ref succeeded);
                }
                else
                {
                    Interlocked.Increment(ref failed);
                }

                if (checkOutcome.OpenedIncident)
                {
                    Interlocked.Increment(ref incidentsOpened);
                }

                if (checkOutcome.ResolvedIncident)
                {
                    Interlocked.Increment(ref incidentsResolved);
                }
            }
            finally
            {
                semaphore.Release();
            }
        });

        await Task.WhenAll(tasks);

        return new MonitoringCycleSummary(
            dueMonitors.Count,
            succeeded,
            failed,
            incidentsOpened,
            incidentsResolved);
    }

    private async Task<SingleCheckCycleResult> ExecuteAndPersistSingleMonitorAsync(
        DomainMonitor leasedMonitor,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var executor = scope.ServiceProvider.GetRequiredService<IMonitorCheckExecutor>();
            var dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var incidentCoordinator = scope.ServiceProvider.GetRequiredService<IncidentLifecycleCoordinator>();

            var result = await executor.ExecuteAsync(leasedMonitor, cancellationToken);

            var trackedMonitor = await dbContext.Monitors
                .SingleOrDefaultAsync(m => m.Id == leasedMonitor.Id, cancellationToken);

            if (trackedMonitor is null)
            {
                logger.LogInformation(
                    "Monitor {MonitorId} was deleted while its check was in flight; skipping persistence.",
                    leasedMonitor.Id);
                return new SingleCheckCycleResult(result.IsSuccess, false, false);
            }

            if (!trackedMonitor.IsActive)
            {
                logger.LogInformation(
                    "Monitor {MonitorId} was paused while its check was in flight; skipping incident evaluation.",
                    leasedMonitor.Id);
                return new SingleCheckCycleResult(result.IsSuccess, false, false);
            }

            var activeOpenIncident = await dbContext.Incidents
                .SingleOrDefaultAsync(
                    i => i.MonitorId == trackedMonitor.Id && i.Status == IncidentStatus.Open,
                    cancellationToken);

            var outcome = incidentCoordinator.EvaluateCheck(trackedMonitor, result, activeOpenIncident);

            dbContext.MonitorChecks.Add(outcome.Check);
            if (outcome.OpenedIncident is not null)
            {
                dbContext.Incidents.Add(outcome.OpenedIncident);
            }

            // Persist check record, monitor status/counter, and incident transition atomically.
            await dbContext.SaveChangesAsync(cancellationToken);

            logger.LogDebug(
                "Check persisted for Monitor {MonitorId}: IsUp={IsUp}, StatusCode={StatusCode}, LatencyMs={LatencyMs}, ConsecutiveFailures={ConsecutiveFailures}, OpenedIncident={OpenedIncidentId}, ResolvedIncident={ResolvedIncidentId}",
                trackedMonitor.Id,
                outcome.Check.IsUp,
                outcome.Check.StatusCode,
                outcome.Check.ResponseTimeMs,
                trackedMonitor.ConsecutiveFailures,
                outcome.OpenedIncident?.Id,
                outcome.ResolvedIncident?.Id);

            // Dispatch notifications AFTER atomic DB commit with strict fault isolation.
            await incidentCoordinator.DispatchNotificationsSafelyAsync(trackedMonitor, outcome, cancellationToken);

            return new SingleCheckCycleResult(
                result.IsSuccess,
                outcome.OpenedIncident is not null,
                outcome.ResolvedIncident is not null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Unexpected error while executing or persisting check for Monitor {MonitorId}.",
                leasedMonitor.Id);
            return new SingleCheckCycleResult(false, false, false);
        }
    }

    private readonly record struct SingleCheckCycleResult(
        bool IsSuccess,
        bool OpenedIncident,
        bool ResolvedIncident);
}
