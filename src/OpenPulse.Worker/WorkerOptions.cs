namespace OpenPulse.Worker;

/// <summary>
/// Configuration options for the background worker foundation.
/// </summary>
public sealed class WorkerOptions
{
    public const string SectionName = "Worker";

    public int HeartbeatIntervalSeconds { get; set; } = 5;
}
