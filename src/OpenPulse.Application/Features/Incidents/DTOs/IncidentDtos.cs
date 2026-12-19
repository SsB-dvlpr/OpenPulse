namespace OpenPulse.Application.Features.Incidents.DTOs;

public sealed record IncidentResponse(
    Guid Id,
    Guid MonitorId,
    string MonitorName,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? ResolvedAt,
    long? DurationSeconds,
    int FailureCount,
    string? InitialError);

public sealed record IncidentListQuery(
    int Page = 1,
    int PageSize = 20,
    string? Status = null,
    Guid? MonitorId = null);
