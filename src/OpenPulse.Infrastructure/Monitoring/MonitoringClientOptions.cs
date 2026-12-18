namespace OpenPulse.Infrastructure.Monitoring;

/// <summary>
/// Configuration options for the SSRF-protected outbound HTTP monitoring probe client.
/// </summary>
public sealed class MonitoringClientOptions
{
    public const string SectionName = "Monitoring";
    public const string HttpClientName = "OpenPulseMonitorProbe";

    /// <summary>
    /// Secure default is false (blocks loopback, private, link-local, and cloud metadata IPs).
    /// Must only be enabled intentionally on trusted private networks.
    /// </summary>
    public bool AllowPrivateNetworkTargets { get; set; } = false;

    /// <summary>
    /// Conservative retry count for transient socket/network errors only (never retried on timeouts, SSRF, or HTTP status responses).
    /// </summary>
    public int MaxTransientNetworkRetries { get; set; } = 1;

    public int TransientRetryDelayMs { get; set; } = 200;

    public int MaxConnectionsPerServer { get; set; } = 10;

    public int PooledConnectionLifetimeSeconds { get; set; } = 120;

    public string UserAgent { get; set; } = "OpenPulse-Monitor/2.0";
}
