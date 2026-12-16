using OpenPulse.Domain.Entities;
using OpenPulse.Domain.Enums;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.UnitTests.Domain;

public sealed class IncidentLifecycleTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void OneOrTwoConsecutiveFailures_DoNotOpenIncident()
    {
        var monitor = CreateMonitor();

        var first = monitor.RecordCheckResult(503, 120, "HTTP 503 Service Unavailable", BaseTime.AddMinutes(1));
        Assert.False(first.Check.IsUp);
        Assert.Equal(MonitorStatus.Down, monitor.Status);
        Assert.Equal(1, monitor.ConsecutiveFailures);
        Assert.Null(first.OpenedIncident);
        Assert.Empty(monitor.Incidents);

        var second = monitor.RecordCheckResult(null, 10_000, "Request timed out", BaseTime.AddMinutes(2));
        Assert.False(second.Check.IsUp);
        Assert.Equal(MonitorStatus.Down, monitor.Status);
        Assert.Equal(2, monitor.ConsecutiveFailures);
        Assert.Null(second.OpenedIncident);
        Assert.Empty(monitor.Incidents);
    }

    [Fact]
    public void ThirdConsecutiveFailure_OpensSingleIncident_SubsequentFailuresDoNotDuplicate_AndFirst2xxResolves()
    {
        var monitor = CreateMonitor();

        monitor.RecordCheckResult(500, 95, "HTTP 500", BaseTime.AddMinutes(1));
        monitor.RecordCheckResult(502, 110, "HTTP 502", BaseTime.AddMinutes(2));

        // 3rd consecutive failure -> opens incident
        var thirdTime = BaseTime.AddMinutes(3);
        var third = monitor.RecordCheckResult(503, 130, "HTTP 503 Service Unavailable", thirdTime);

        Assert.NotNull(third.OpenedIncident);
        Assert.Null(third.ResolvedIncident);
        Assert.Single(monitor.Incidents);
        Assert.Equal(IncidentStatus.Open, third.OpenedIncident!.Status);
        Assert.Equal(3, third.OpenedIncident.FailureCount);
        Assert.Equal(thirdTime, third.OpenedIncident.StartedAt);
        Assert.Null(third.OpenedIncident.ResolvedAt);
        Assert.Equal("HTTP 503 Service Unavailable", third.OpenedIncident.InitialError);

        // 4th consecutive failure -> increments existing incident, no duplicate
        var fourthTime = BaseTime.AddMinutes(4);
        var fourth = monitor.RecordCheckResult(503, 140, "HTTP 503 Service Unavailable", fourthTime);

        Assert.Null(fourth.OpenedIncident);
        Assert.Null(fourth.ResolvedIncident);
        Assert.Single(monitor.Incidents);
        Assert.Equal(4, monitor.ConsecutiveFailures);
        Assert.Equal(4, third.OpenedIncident.FailureCount);

        // First 2xx check -> resolves open incident and resets failure counter
        var recoveryTime = BaseTime.AddMinutes(5);
        var recovery = monitor.RecordCheckResult(200, 85, null, recoveryTime);

        Assert.True(recovery.Check.IsUp);
        Assert.Null(recovery.OpenedIncident);
        Assert.NotNull(recovery.ResolvedIncident);
        Assert.Same(third.OpenedIncident, recovery.ResolvedIncident);
        Assert.Equal(MonitorStatus.Up, monitor.Status);
        Assert.Equal(0, monitor.ConsecutiveFailures);
        Assert.Equal(IncidentStatus.Resolved, recovery.ResolvedIncident!.Status);
        Assert.Equal(recoveryTime, recovery.ResolvedIncident.ResolvedAt);
        Assert.Equal(recoveryTime.AddSeconds(monitor.IntervalSeconds), monitor.NextCheckAt);
    }

    [Fact]
    public void RecoveryAfterTwoFailures_ResetsCounterWithoutOpeningIncident()
    {
        var monitor = CreateMonitor();

        monitor.RecordCheckResult(500, 100, "HTTP 500", BaseTime.AddMinutes(1));
        monitor.RecordCheckResult(500, 100, "HTTP 500", BaseTime.AddMinutes(2));
        monitor.RecordCheckResult(204, 50, null, BaseTime.AddMinutes(3));

        Assert.Equal(MonitorStatus.Up, monitor.Status);
        Assert.Equal(0, monitor.ConsecutiveFailures);
        Assert.Empty(monitor.Incidents);

        // Next failure restarts counter at 1.
        var nextFailure = monitor.RecordCheckResult(500, 100, "HTTP 500", BaseTime.AddMinutes(4));
        Assert.Equal(1, monitor.ConsecutiveFailures);
        Assert.Null(nextFailure.OpenedIncident);
    }

    [Theory]
    [InlineData(200, true)]
    [InlineData(204, true)]
    [InlineData(299, true)]
    [InlineData(199, false)]
    [InlineData(302, false)]
    [InlineData(404, false)]
    [InlineData(500, false)]
    [InlineData(null, false)]
    public void StatusCodeClassification_FollowsStrict2xxRule(int? statusCode, bool expectedIsUp)
    {
        Assert.Equal(expectedIsUp, MonitorCheck.IsSuccessStatusCode(statusCode));
    }

    private static DomainMonitor CreateMonitor() =>
        DomainMonitor.Create(
            Guid.CreateVersion7(),
            "Core API",
            "https://api.example.com/health",
            HttpMethodType.GET,
            60,
            10,
            BaseTime);
}
