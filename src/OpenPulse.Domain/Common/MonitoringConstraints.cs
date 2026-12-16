namespace OpenPulse.Domain.Common;

/// <summary>
/// Core domain bounds and limits approved in Stage 0/1 specifications.
/// </summary>
public static class MonitoringConstraints
{
    public const int MinIntervalSeconds = 60;
    public const int MaxIntervalSeconds = 86_400;
    public const int DefaultIntervalSeconds = 60;

    public const int MinTimeoutSeconds = 1;
    public const int DefaultTimeoutSeconds = 10;
    public const int MaxTimeoutSeconds = 30;

    public const int IncidentFailureThreshold = 3;

    public const int MinHttpStatusCode = 100;
    public const int MaxHttpStatusCode = 599;
    public const int MinSuccessStatusCode = 200;
    public const int MaxSuccessStatusCode = 299;

    public const int MaxEmailLength = 255;
    public const int MaxPasswordHashLength = 255;
    public const int MaxRefreshTokenHashLength = 255;
    public const int MaxDisplayNameLength = 100;
    public const int MaxMonitorNameLength = 120;
    public const int MaxUrlLength = 2048;
    public const int MaxErrorMessageLength = 500;
    public const int MaxChannelNameLength = 100;
}
