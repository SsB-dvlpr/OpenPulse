namespace OpenPulse.Worker;

/// <summary>
/// Configuration options for the background monitoring scheduler.
/// </summary>
public sealed class WorkerOptions
{
    public const string SectionName = "Worker";

    /// <summary>
    /// Polling cadence in seconds for discovering due active monitors.
    /// </summary>
    public int PollingIntervalSeconds { get; set; } = 10;

    /// <summary>
    /// Maximum number of concurrent outbound HTTP checks per worker instance.
    /// </summary>
    public int MaxConcurrency { get; set; } = 10;

    /// <summary>
    /// Maximum number of due monitors claimed per polling tick.
    /// </summary>
    public int BatchSize { get; set; } = 50;
}
