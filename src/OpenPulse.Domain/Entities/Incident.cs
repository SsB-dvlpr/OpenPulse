using OpenPulse.Domain.Common;
using OpenPulse.Domain.Enums;

namespace OpenPulse.Domain.Entities;

/// <summary>
/// Tracks an outage opened after 3 consecutive failures and auto-resolved on recovery.
/// </summary>
public sealed class Incident
{
    private Incident()
    {
    }

    public Guid Id { get; private set; }
    public Guid MonitorId { get; private set; }
    public IncidentStatus Status { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }
    public int FailureCount { get; private set; }
    public string? InitialError { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public Monitor Monitor { get; private set; } = null!;

    public static Incident Open(
        Guid monitorId,
        DateTimeOffset startedAt,
        int failureCount,
        string? initialError)
    {
        if (monitorId == Guid.Empty)
        {
            throw new DomainException("Monitor ID is required to open an incident.");
        }

        if (failureCount < MonitoringConstraints.IncidentFailureThreshold)
        {
            throw new DomainException(
                $"An incident requires at least {MonitoringConstraints.IncidentFailureThreshold} consecutive failures.");
        }

        var sanitizedError = SanitizeInitialError(initialError);

        return new Incident
        {
            Id = Guid.CreateVersion7(),
            MonitorId = monitorId,
            Status = IncidentStatus.Open,
            StartedAt = startedAt,
            ResolvedAt = null,
            FailureCount = failureCount,
            InitialError = sanitizedError,
            CreatedAt = startedAt,
            UpdatedAt = startedAt
        };
    }

    public void RecordAdditionalFailure(DateTimeOffset utcNow)
    {
        if (Status != IncidentStatus.Open)
        {
            throw new DomainException("Cannot record additional failures on a resolved incident.");
        }

        FailureCount++;
        UpdatedAt = utcNow;
    }

    public void Resolve(DateTimeOffset resolvedAt)
    {
        if (Status != IncidentStatus.Open)
        {
            throw new DomainException("Incident is already resolved.");
        }

        if (resolvedAt < StartedAt)
        {
            throw new DomainException("Incident resolution time cannot precede its start time.");
        }

        Status = IncidentStatus.Resolved;
        ResolvedAt = resolvedAt;
        UpdatedAt = resolvedAt;
    }

    private static string? SanitizeInitialError(string? initialError)
    {
        if (string.IsNullOrWhiteSpace(initialError))
        {
            return null;
        }

        var trimmed = initialError.Trim();
        return trimmed.Length <= MonitoringConstraints.MaxErrorMessageLength
            ? trimmed
            : trimmed[..MonitoringConstraints.MaxErrorMessageLength];
    }
}
