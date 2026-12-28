using OpenPulse.Domain.Common;
using OpenPulse.Domain.Enums;

namespace OpenPulse.Domain.Entities;

/// <summary>
/// Captures the check record and any incident transition produced by evaluating a probe result.
/// </summary>
public sealed record MonitorCheckOutcome(
    MonitorCheck Check,
    Incident? OpenedIncident,
    Incident? ResolvedIncident);

/// <summary>
/// User-configured HTTP/HTTPS endpoint with scheduling state and incident evaluation rules.
/// </summary>
public sealed class Monitor
{
    private readonly List<MonitorCheck> _checks = [];
    private readonly List<Incident> _incidents = [];

    private Monitor()
    {
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Url { get; private set; } = string.Empty;
    public HttpMethodType HttpMethod { get; private set; }
    public int IntervalSeconds { get; private set; }
    public int TimeoutSeconds { get; private set; }
    public MonitorStatus Status { get; private set; }
    public bool IsActive { get; private set; }
    public int ConsecutiveFailures { get; private set; }
    public DateTimeOffset? LastCheckedAt { get; private set; }
    public DateTimeOffset NextCheckAt { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public User User { get; private set; } = null!;
    public IReadOnlyCollection<MonitorCheck> Checks => _checks.AsReadOnly();
    public IReadOnlyCollection<Incident> Incidents => _incidents.AsReadOnly();

    public static Monitor Create(
        Guid userId,
        string name,
        string url,
        HttpMethodType httpMethod,
        int intervalSeconds,
        int timeoutSeconds,
        DateTimeOffset utcNow)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("User ID is required to create a monitor.");
        }

        var validatedName = ValidateName(name);
        var validatedUrl = ValidateUrl(url);
        ValidateHttpMethod(httpMethod);
        ValidateInterval(intervalSeconds);
        ValidateTimeout(timeoutSeconds);

        return new Monitor
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            Name = validatedName,
            Url = validatedUrl,
            HttpMethod = httpMethod,
            IntervalSeconds = intervalSeconds,
            TimeoutSeconds = timeoutSeconds,
            Status = MonitorStatus.Pending,
            IsActive = true,
            ConsecutiveFailures = 0,
            LastCheckedAt = null,
            NextCheckAt = utcNow,
            LockedUntil = null,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        };
    }

    public void UpdateConfiguration(
        string name,
        string url,
        HttpMethodType httpMethod,
        int intervalSeconds,
        int timeoutSeconds,
        DateTimeOffset utcNow)
    {
        var validatedName = ValidateName(name);
        var validatedUrl = ValidateUrl(url);
        ValidateHttpMethod(httpMethod);
        ValidateInterval(intervalSeconds);
        ValidateTimeout(timeoutSeconds);

        if (Url != validatedUrl || HttpMethod != httpMethod || TimeoutSeconds != timeoutSeconds)
        {
            // Discard any in-flight result for the old probe configuration.
            LockedUntil = null;
            NextCheckAt = utcNow;
        }

        Name = validatedName;
        Url = validatedUrl;
        HttpMethod = httpMethod;
        IntervalSeconds = intervalSeconds;
        TimeoutSeconds = timeoutSeconds;
        UpdatedAt = utcNow;
    }

    public void Pause(DateTimeOffset utcNow)
    {
        if (!IsActive && Status == MonitorStatus.Paused)
        {
            return;
        }

        IsActive = false;
        Status = MonitorStatus.Paused;
        LockedUntil = null;
        UpdatedAt = utcNow;
    }

    public void Resume(DateTimeOffset utcNow)
    {
        if (IsActive && Status != MonitorStatus.Paused)
        {
            return;
        }

        IsActive = true;
        Status = MonitorStatus.Pending;
        NextCheckAt = utcNow;
        LockedUntil = null;
        UpdatedAt = utcNow;
    }

    /// <summary>
    /// Records a single completed HTTP probe measurement and advances scheduling metadata
    /// without triggering incident lifecycle transitions (incident automation belongs to Stage 6).
    /// </summary>
    public MonitorCheck RecordProbeMeasurement(
        int? statusCode,
        int responseTimeMs,
        string? errorMessage,
        DateTimeOffset checkedAt)
    {
        var check = MonitorCheck.Create(Id, statusCode, responseTimeMs, errorMessage, checkedAt);
        _checks.Add(check);

        LastCheckedAt = checkedAt;
        NextCheckAt = checkedAt.AddSeconds(IntervalSeconds);
        LockedUntil = null;
        UpdatedAt = checkedAt;

        if (check.IsUp)
        {
            Status = MonitorStatus.Up;
            ConsecutiveFailures = 0;
        }
        else
        {
            Status = MonitorStatus.Down;
            ConsecutiveFailures++;
        }

        return check;
    }

    /// <summary>
    /// Applies a completed HTTP check result, updates scheduling metadata,
    /// and enforces the 3-consecutive-failure incident open / first-2xx auto-resolve rules.
    /// </summary>
    public MonitorCheckOutcome RecordCheckResult(
        int? statusCode,
        int responseTimeMs,
        string? errorMessage,
        DateTimeOffset checkedAt,
        Incident? activeOpenIncident = null)
    {
        var check = MonitorCheck.Create(Id, statusCode, responseTimeMs, errorMessage, checkedAt);
        _checks.Add(check);

        var openIncident = activeOpenIncident
            ?? _incidents.FirstOrDefault(incident => incident.Status == IncidentStatus.Open);

        if (openIncident is not null && openIncident.MonitorId != Id)
        {
            throw new DomainException("Active incident does not belong to this monitor.");
        }

        LastCheckedAt = checkedAt;
        NextCheckAt = checkedAt.AddSeconds(IntervalSeconds);
        LockedUntil = null;
        UpdatedAt = checkedAt;

        if (check.IsUp)
        {
            Status = MonitorStatus.Up;
            ConsecutiveFailures = 0;

            Incident? resolvedIncident = null;
            if (openIncident is not null)
            {
                openIncident.Resolve(checkedAt);
                resolvedIncident = openIncident;
            }

            return new MonitorCheckOutcome(check, OpenedIncident: null, ResolvedIncident: resolvedIncident);
        }

        Status = MonitorStatus.Down;
        ConsecutiveFailures++;

        if (openIncident is not null)
        {
            openIncident.RecordAdditionalFailure(checkedAt);
            return new MonitorCheckOutcome(check, OpenedIncident: null, ResolvedIncident: null);
        }

        if (ConsecutiveFailures >= MonitoringConstraints.IncidentFailureThreshold)
        {
            var initialError = check.ErrorMessage
                ?? (statusCode.HasValue ? $"HTTP {statusCode.Value}" : "Check failed.");
            var openedIncident = Incident.Open(Id, checkedAt, ConsecutiveFailures, initialError);
            _incidents.Add(openedIncident);
            return new MonitorCheckOutcome(check, OpenedIncident: openedIncident, ResolvedIncident: null);
        }

        return new MonitorCheckOutcome(check, OpenedIncident: null, ResolvedIncident: null);
    }

    private static string ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("Monitor name is required.");
        }

        var trimmed = name.Trim();
        if (trimmed.Length > MonitoringConstraints.MaxMonitorNameLength)
        {
            throw new DomainException(
                $"Monitor name cannot exceed {MonitoringConstraints.MaxMonitorNameLength} characters.");
        }

        return trimmed;
    }

    private static string ValidateUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new DomainException("Monitor URL is required.");
        }

        var trimmed = url.Trim();
        if (trimmed.Length > MonitoringConstraints.MaxUrlLength)
        {
            throw new DomainException(
                $"Monitor URL cannot exceed {MonitoringConstraints.MaxUrlLength} characters.");
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var parsedUri) ||
            (parsedUri.Scheme != Uri.UriSchemeHttp && parsedUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new DomainException("Monitor URL must be a valid absolute HTTP or HTTPS URL.");
        }

        // PostgreSQL enforces a lowercase scheme. Preserve the case-sensitive path and query.
        return parsedUri.Scheme + trimmed[parsedUri.Scheme.Length..];
    }

    private static void ValidateHttpMethod(HttpMethodType httpMethod)
    {
        if (!Enum.IsDefined(httpMethod))
        {
            throw new DomainException("Only GET and HEAD HTTP methods are supported.");
        }
    }

    private static void ValidateInterval(int intervalSeconds)
    {
        if (intervalSeconds < MonitoringConstraints.MinIntervalSeconds ||
            intervalSeconds > MonitoringConstraints.MaxIntervalSeconds)
        {
            throw new DomainException(
                $"Check interval must be between {MonitoringConstraints.MinIntervalSeconds} and {MonitoringConstraints.MaxIntervalSeconds} seconds.");
        }
    }

    private static void ValidateTimeout(int timeoutSeconds)
    {
        if (timeoutSeconds < MonitoringConstraints.MinTimeoutSeconds ||
            timeoutSeconds > MonitoringConstraints.MaxTimeoutSeconds)
        {
            throw new DomainException(
                $"Timeout must be between {MonitoringConstraints.MinTimeoutSeconds} and {MonitoringConstraints.MaxTimeoutSeconds} seconds.");
        }
    }
}
