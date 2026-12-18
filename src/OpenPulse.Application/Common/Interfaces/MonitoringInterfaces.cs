using System.Net;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.Application.Common.Interfaces;

/// <summary>
/// Outcome of executing a single outbound HTTP health probe.
/// </summary>
public sealed record MonitorCheckExecutionResult(
    bool IsSuccess,
    int? StatusCode,
    int ResponseTimeMs,
    string? ErrorMessage,
    DateTimeOffset CheckedAt);

/// <summary>
/// Executes a single SSRF-protected HTTP probe for a monitor.
/// </summary>
public interface IMonitorCheckExecutor
{
    Task<MonitorCheckExecutionResult> ExecuteAsync(
        DomainMonitor monitor,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Atomically claims due active monitors using PostgreSQL row leasing (FOR UPDATE SKIP LOCKED)
/// so overlapping checks cannot execute for the same monitor.
/// </summary>
public interface IMonitorLeaseStore
{
    Task<IReadOnlyList<DomainMonitor>> ClaimDueMonitorsAsync(
        int batchSize,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Abstraction over DNS hostname resolution for deterministic SSRF ConnectCallback testing.
/// </summary>
public interface IDnsResolver
{
    Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken = default);
}
