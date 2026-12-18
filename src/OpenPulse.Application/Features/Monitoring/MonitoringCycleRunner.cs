using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenPulse.Application.Common.Interfaces;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.Application.Features.Monitoring;

public sealed record MonitoringCycleSummary(
    int ClaimedCount,
    int SucceededCount,
    int FailedCount);

public interface IMonitoringCycleRunner
{
    Task<MonitoringCycleSummary> RunOnceAsync(
        int batchSize,
        int maxConcurrency,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Coordinates a single scheduling tick: claims due active monitors atomically,
/// executes checks concurrently under a bounded SemaphoreSlim limit, and persists
/// MonitorCheck rows using isolated per-check DI scopes (preventing captive DbContext bugs).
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
            return new MonitoringCycleSummary(0, 0, 0);
        }

        var succeeded = 0;
        var failed = 0;

        using var semaphore = new SemaphoreSlim(effectiveConcurrency, effectiveConcurrency);

        var tasks = dueMonitors.Select(async monitor =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                var isSuccess = await ExecuteAndPersistSingleMonitorAsync(monitor, cancellationToken);
                if (isSuccess)
                {
                    Interlocked.Increment(ref succeeded);
                }
                else
                {
                    Interlocked.Increment(ref failed);
                }
            }
            finally
            {
                semaphore.Release();
            }
        });

        await Task.WhenAll(tasks);

        return new MonitoringCycleSummary(dueMonitors.Count, succeeded, failed);
    }

    private async Task<bool> ExecuteAndPersistSingleMonitorAsync(
        DomainMonitor leasedMonitor,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var executor = scope.ServiceProvider.GetRequiredService<IMonitorCheckExecutor>();
            var dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

            var result = await executor.ExecuteAsync(leasedMonitor, cancellationToken);

            var trackedMonitor = await dbContext.Monitors
                .SingleOrDefaultAsync(m => m.Id == leasedMonitor.Id, cancellationToken);

            if (trackedMonitor is null)
            {
                logger.LogInformation(
                    "Monitor {MonitorId} was deleted while its check was in flight; skipping persistence.",
                    leasedMonitor.Id);
                return result.IsSuccess;
            }

            // Stage 5 boundary: record check & update monitor schedule/status without opening incidents (Stage 6).
            var check = trackedMonitor.RecordProbeMeasurement(
                result.StatusCode,
                result.ResponseTimeMs,
                result.ErrorMessage,
                result.CheckedAt);

            dbContext.MonitorChecks.Add(check);
            await dbContext.SaveChangesAsync(cancellationToken);

            logger.LogDebug(
                "Check persisted for Monitor {MonitorId}: IsUp={IsUp}, StatusCode={StatusCode}, LatencyMs={LatencyMs}",
                trackedMonitor.Id,
                check.IsUp,
                check.StatusCode,
                check.ResponseTimeMs);

            return result.IsSuccess;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Never allow a single faulty target or transient DB error to crash the scheduler cycle.
            logger.LogError(
                ex,
                "Unexpected error while executing or persisting check for Monitor {MonitorId}.",
                leasedMonitor.Id);
            return false;
        }
    }
}
