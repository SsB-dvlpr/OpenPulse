using OpenPulse.Application.Features.Incidents.DTOs;

namespace OpenPulse.Application.Features.Dashboard.DTOs;

public sealed record RecentMonitorCheckResponse(
    long Id,
    Guid MonitorId,
    string MonitorName,
    bool IsUp,
    int? StatusCode,
    int ResponseTimeMs,
    string? ErrorMessage,
    DateTimeOffset CheckedAt);

public sealed record DashboardSummaryResponse(
    int TotalMonitors,
    int ActiveMonitors,
    int UpCount,
    int DownCount,
    int PausedCount,
    int PendingCount,
    int ActiveIncidentsCount,
    decimal? Uptime24hPercent,
    int? AverageResponseTime24hMs,
    IReadOnlyList<RecentMonitorCheckResponse> RecentChecks,
    IReadOnlyList<IncidentResponse> RecentIncidents);
