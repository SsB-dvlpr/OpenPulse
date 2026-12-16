using OpenPulse.Domain.Common;

namespace OpenPulse.Domain.Entities;

/// <summary>
/// Immutable log entry capturing the outcome of a single HTTP health probe.
/// </summary>
public sealed class MonitorCheck
{
    private MonitorCheck()
    {
    }

    public long Id { get; private set; }
    public Guid MonitorId { get; private set; }
    public bool IsUp { get; private set; }
    public short? StatusCode { get; private set; }
    public int ResponseTimeMs { get; private set; }
    public string? ErrorMessage { get; private set; }
    public DateTimeOffset CheckedAt { get; private set; }

    public Monitor Monitor { get; private set; } = null!;

    public static bool IsSuccessStatusCode(int? statusCode)
        => statusCode is >= MonitoringConstraints.MinSuccessStatusCode
            and <= MonitoringConstraints.MaxSuccessStatusCode;

    public static MonitorCheck Create(
        Guid monitorId,
        int? statusCode,
        int responseTimeMs,
        string? errorMessage,
        DateTimeOffset checkedAt)
    {
        if (monitorId == Guid.Empty)
        {
            throw new DomainException("Monitor ID is required for a monitor check.");
        }

        if (statusCode.HasValue &&
            (statusCode.Value < MonitoringConstraints.MinHttpStatusCode ||
             statusCode.Value > MonitoringConstraints.MaxHttpStatusCode))
        {
            throw new DomainException(
                $"HTTP status code must be between {MonitoringConstraints.MinHttpStatusCode} and {MonitoringConstraints.MaxHttpStatusCode}.");
        }

        if (responseTimeMs < 0)
        {
            throw new DomainException("Response time in milliseconds cannot be negative.");
        }

        var isUp = IsSuccessStatusCode(statusCode);
        var sanitizedError = isUp ? null : SanitizeErrorMessage(errorMessage);

        return new MonitorCheck
        {
            MonitorId = monitorId,
            IsUp = isUp,
            StatusCode = statusCode.HasValue ? (short)statusCode.Value : null,
            ResponseTimeMs = responseTimeMs,
            ErrorMessage = sanitizedError,
            CheckedAt = checkedAt
        };
    }

    private static string? SanitizeErrorMessage(string? errorMessage)
    {
        if (string.IsNullOrWhiteSpace(errorMessage))
        {
            return null;
        }

        var trimmed = errorMessage.Trim();
        return trimmed.Length <= MonitoringConstraints.MaxErrorMessageLength
            ? trimmed
            : trimmed[..MonitoringConstraints.MaxErrorMessageLength];
    }
}
