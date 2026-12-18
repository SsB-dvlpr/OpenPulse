namespace OpenPulse.Application.Features.Monitors.DTOs;

public sealed record MonitorCheckResponse(
    long Id,
    Guid MonitorId,
    bool IsUp,
    int? StatusCode,
    int ResponseTimeMs,
    string? ErrorMessage,
    DateTimeOffset CheckedAt);

public sealed record MonitorCheckHistoryQuery(
    int Page = 1,
    int PageSize = 20,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    bool? IsUp = null);
