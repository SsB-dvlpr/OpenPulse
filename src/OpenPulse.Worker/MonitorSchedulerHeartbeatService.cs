using Microsoft.Extensions.Options;

namespace OpenPulse.Worker;

/// <summary>
/// Stage 2 background worker foundation demonstrating independent host execution,
/// structured logging, PeriodicTimer scheduling, and graceful CancellationToken shutdown.
/// Actual HTTP monitoring probes will be implemented in Stage 5.
/// </summary>
public sealed class MonitorSchedulerHeartbeatService(
    IOptions<WorkerOptions> options,
    ILogger<MonitorSchedulerHeartbeatService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalSeconds = Math.Max(1, options.Value.HeartbeatIntervalSeconds);
        var interval = TimeSpan.FromSeconds(intervalSeconds);

        logger.LogInformation(
            "OpenPulse.Worker heartbeat service started with {IntervalSeconds}s cadence.",
            intervalSeconds);

        using var timer = new PeriodicTimer(interval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                logger.LogInformation(
                    "OpenPulse.Worker heartbeat at {TimestampUtc:O} — worker host is healthy and ready for Stage 5 scheduling.",
                    DateTimeOffset.UtcNow);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation(
                "OpenPulse.Worker received cancellation signal and is shutting down gracefully.");
        }
    }
}
