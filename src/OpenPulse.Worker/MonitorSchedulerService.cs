using System.Diagnostics;
using Microsoft.Extensions.Options;
using OpenPulse.Application.Features.Monitoring;

namespace OpenPulse.Worker;

/// <summary>
/// Continuous background scheduler that polls PostgreSQL for due active monitors on a
/// PeriodicTimer tick, delegates execution to IMonitoringCycleRunner with bounded concurrency,
/// and handles graceful shutdown via CancellationToken.
/// </summary>
public sealed class MonitorSchedulerService(
    IMonitoringCycleRunner cycleRunner,
    IOptions<WorkerOptions> optionsAccessor,
    ILogger<MonitorSchedulerService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = optionsAccessor.Value;
        var pollingSeconds = Math.Max(1, options.PollingIntervalSeconds);
        var maxConcurrency = Math.Max(1, options.MaxConcurrency);
        var batchSize = Math.Max(1, options.BatchSize);

        logger.LogInformation(
            "OpenPulse.Worker MonitorSchedulerService started (PollingInterval={PollingSeconds}s, MaxConcurrency={MaxConcurrency}, BatchSize={BatchSize}).",
            pollingSeconds,
            maxConcurrency,
            batchSize);

        // Run an initial cycle immediately on startup so due monitors do not wait for the first tick.
        await ExecuteTickSafeAsync(batchSize, maxConcurrency, stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(pollingSeconds));

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await ExecuteTickSafeAsync(batchSize, maxConcurrency, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation(
                "OpenPulse.Worker MonitorSchedulerService received cancellation signal and is shutting down gracefully.");
        }
    }

    private async Task ExecuteTickSafeAsync(
        int batchSize,
        int maxConcurrency,
        CancellationToken stoppingToken)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var summary = await cycleRunner.RunOnceAsync(batchSize, maxConcurrency, stoppingToken);
            stopwatch.Stop();

            if (summary.ClaimedCount > 0)
            {
                logger.LogInformation(
                    "Scheduler tick completed in {ElapsedMs}ms: Claimed={Claimed}, Succeeded={Succeeded}, Failed={Failed}, IncidentsOpened={IncidentsOpened}, IncidentsResolved={IncidentsResolved}.",
                    stopwatch.ElapsedMilliseconds,
                    summary.ClaimedCount,
                    summary.SucceededCount,
                    summary.FailedCount,
                    summary.IncidentsOpenedCount,
                    summary.IncidentsResolvedCount);
            }
            else
            {
                logger.LogDebug(
                    "Scheduler tick completed in {ElapsedMs}ms: no due monitors found.",
                    stopwatch.ElapsedMilliseconds);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            logger.LogError(
                ex,
                "Scheduler tick failed after {ElapsedMs}ms; worker will continue on the next tick.",
                stopwatch.ElapsedMilliseconds);
        }
    }
}
