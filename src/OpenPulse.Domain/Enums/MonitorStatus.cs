namespace OpenPulse.Domain.Enums;

/// <summary>
/// Current operational state of a monitor.
/// </summary>
public enum MonitorStatus
{
    Pending = 0,
    Up = 1,
    Down = 2,
    Paused = 3
}
