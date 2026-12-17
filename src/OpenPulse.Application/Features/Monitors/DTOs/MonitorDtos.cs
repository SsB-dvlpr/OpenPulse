namespace OpenPulse.Application.Features.Monitors.DTOs;

public sealed record CreateMonitorRequest(
    string Name,
    string Url,
    string HttpMethod,
    int IntervalSeconds,
    int? TimeoutSeconds = null);

public sealed record UpdateMonitorRequest(
    string Name,
    string Url,
    string HttpMethod,
    int IntervalSeconds,
    int? TimeoutSeconds = null);

public sealed record MonitorListQuery(
    int Page = 1,
    int PageSize = 20,
    string? Status = null,
    bool? IsActive = null,
    string? Search = null);

public sealed record MonitorResponse(
    Guid Id,
    string Name,
    string Url,
    string HttpMethod,
    int IntervalSeconds,
    int TimeoutSeconds,
    string Status,
    bool IsActive,
    int ConsecutiveFailures,
    DateTimeOffset? LastCheckedAt,
    DateTimeOffset NextCheckAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record MonitorDetailResponse(
    Guid Id,
    string Name,
    string Url,
    string HttpMethod,
    int IntervalSeconds,
    int TimeoutSeconds,
    string Status,
    bool IsActive,
    int ConsecutiveFailures,
    DateTimeOffset? LastCheckedAt,
    DateTimeOffset NextCheckAt,
    decimal? Uptime24hPercent,
    int? AverageResponseTime24hMs,
    bool HasOpenIncident,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
