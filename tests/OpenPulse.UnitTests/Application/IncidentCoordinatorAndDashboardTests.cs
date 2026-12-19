using Microsoft.Extensions.Logging.Abstractions;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Features.Dashboard;
using OpenPulse.Application.Features.Monitoring;
using OpenPulse.Domain.Entities;
using OpenPulse.Domain.Enums;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.UnitTests.Application;

public sealed class IncidentCoordinatorAndDashboardTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task OneAndTwoFailures_DoNotOpenIncident_OrDispatchNotification()
    {
        var dispatcher = new RecordingNotificationDispatcher();
        var coordinator = CreateCoordinator(dispatcher);
        var monitor = CreateMonitor();

        var first = coordinator.EvaluateCheck(monitor, FailResult(503, BaseTime.AddMinutes(1)), null);
        await coordinator.DispatchNotificationsSafelyAsync(monitor, first);

        Assert.Equal(1, monitor.ConsecutiveFailures);
        Assert.Null(first.OpenedIncident);
        Assert.Empty(dispatcher.OpenedNotifications);

        var second = coordinator.EvaluateCheck(monitor, FailResult(503, BaseTime.AddMinutes(2)), null);
        await coordinator.DispatchNotificationsSafelyAsync(monitor, second);

        Assert.Equal(2, monitor.ConsecutiveFailures);
        Assert.Null(second.OpenedIncident);
        Assert.Empty(dispatcher.OpenedNotifications);
    }

    [Fact]
    public async Task TwoFailures_ThenSuccess_ThenTwoFailures_ResetsCounter_NeverOpensIncident()
    {
        var dispatcher = new RecordingNotificationDispatcher();
        var coordinator = CreateCoordinator(dispatcher);
        var monitor = CreateMonitor();

        coordinator.EvaluateCheck(monitor, FailResult(500, BaseTime.AddMinutes(1)), null);
        coordinator.EvaluateCheck(monitor, FailResult(500, BaseTime.AddMinutes(2)), null);
        Assert.Equal(2, monitor.ConsecutiveFailures);

        var success = coordinator.EvaluateCheck(monitor, SuccessResult(200, BaseTime.AddMinutes(3)), null);
        await coordinator.DispatchNotificationsSafelyAsync(monitor, success);
        Assert.Equal(0, monitor.ConsecutiveFailures);
        Assert.Equal(MonitorStatus.Up, monitor.Status);

        coordinator.EvaluateCheck(monitor, FailResult(500, BaseTime.AddMinutes(4)), null);
        var fourthCheck = coordinator.EvaluateCheck(monitor, FailResult(500, BaseTime.AddMinutes(5)), null);
        await coordinator.DispatchNotificationsSafelyAsync(monitor, fourthCheck);

        Assert.Equal(2, monitor.ConsecutiveFailures);
        Assert.Null(fourthCheck.OpenedIncident);
        Assert.Empty(monitor.Incidents);
        Assert.Empty(dispatcher.OpenedNotifications);
        Assert.Empty(dispatcher.ResolvedNotifications);
    }

    [Fact]
    public async Task ThreeConsecutiveFailures_OpensSingleIncident_SubsequentFailuresDoNotRetrigger_AndRecoveryResolves()
    {
        var dispatcher = new RecordingNotificationDispatcher();
        var coordinator = CreateCoordinator(dispatcher);
        var monitor = CreateMonitor();

        coordinator.EvaluateCheck(monitor, FailResult(503, BaseTime.AddMinutes(1)), null);
        coordinator.EvaluateCheck(monitor, FailResult(503, BaseTime.AddMinutes(2)), null);

        // 3rd failure opens incident and notifies once
        var third = coordinator.EvaluateCheck(monitor, FailResult(503, BaseTime.AddMinutes(3)), null);
        await coordinator.DispatchNotificationsSafelyAsync(monitor, third);

        Assert.NotNull(third.OpenedIncident);
        Assert.Single(monitor.Incidents);
        Assert.Single(dispatcher.OpenedNotifications);
        Assert.Equal(third.OpenedIncident!.Id, dispatcher.OpenedNotifications[0].IncidentId);

        var activeIncident = third.OpenedIncident;

        // 4th and 5th failures do NOT create duplicates and do NOT re-trigger open notification
        var fourth = coordinator.EvaluateCheck(monitor, FailResult(503, BaseTime.AddMinutes(4)), activeIncident);
        await coordinator.DispatchNotificationsSafelyAsync(monitor, fourth);
        var fifth = coordinator.EvaluateCheck(monitor, FailResult(503, BaseTime.AddMinutes(5)), activeIncident);
        await coordinator.DispatchNotificationsSafelyAsync(monitor, fifth);

        Assert.Single(monitor.Incidents);
        Assert.Equal(5, monitor.ConsecutiveFailures);
        Assert.Equal(5, activeIncident.FailureCount);
        Assert.Single(dispatcher.OpenedNotifications);
        Assert.Empty(dispatcher.ResolvedNotifications);

        // First 200 OK resolves incident with ResolvedAt and notifies resolved once
        var recoveryTime = BaseTime.AddMinutes(6);
        var recovery = coordinator.EvaluateCheck(monitor, SuccessResult(200, recoveryTime), activeIncident);
        await coordinator.DispatchNotificationsSafelyAsync(monitor, recovery);

        Assert.Equal(MonitorStatus.Up, monitor.Status);
        Assert.Equal(0, monitor.ConsecutiveFailures);
        Assert.Equal(IncidentStatus.Resolved, activeIncident.Status);
        Assert.Equal(recoveryTime, activeIncident.ResolvedAt);
        Assert.Single(dispatcher.ResolvedNotifications);
        Assert.Equal(activeIncident.Id, dispatcher.ResolvedNotifications[0].IncidentId);
        Assert.Equal(recoveryTime, dispatcher.ResolvedNotifications[0].ResolvedAt);
    }

    [Fact]
    public async Task NotificationDispatcherFailure_IsFaultIsolated_DoesNotThrow()
    {
        var coordinator = CreateCoordinator(new ThrowingNotificationDispatcher());
        var monitor = CreateMonitor();

        coordinator.EvaluateCheck(monitor, FailResult(500, BaseTime.AddMinutes(1)), null);
        coordinator.EvaluateCheck(monitor, FailResult(500, BaseTime.AddMinutes(2)), null);
        var opened = coordinator.EvaluateCheck(monitor, FailResult(500, BaseTime.AddMinutes(3)), null);

        // Must swallow non-cancellation notification failures so monitoring persistence is never disrupted.
        await coordinator.DispatchNotificationsSafelyAsync(monitor, opened);

        var resolved = coordinator.EvaluateCheck(monitor, SuccessResult(200, BaseTime.AddMinutes(4)), opened.OpenedIncident);
        await coordinator.DispatchNotificationsSafelyAsync(monitor, resolved);

        Assert.Equal(IncidentStatus.Resolved, opened.OpenedIncident!.Status);
    }

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(0, -1, null)]
    [InlineData(10, 10, 100.00)]
    [InlineData(0, 10, 0.00)]
    [InlineData(2, 3, 66.67)]
    [InlineData(995, 1000, 99.50)]
    public void DashboardMetricsCalculator_ComputesUptimeSafelyWithoutDivisionByZero(
        int success,
        int total,
        double? expected)
    {
        var actual = DashboardMetricsCalculator.CalculateUptimePercentage(success, total);
        Assert.Equal(expected.HasValue ? (decimal)expected.Value : null, actual);
    }

    [Theory]
    [InlineData(null, 0, null)]
    [InlineData(142.4, 5, 142)]
    [InlineData(142.6, 5, 143)]
    public void DashboardMetricsCalculator_ComputesAverageLatencySafely(
        double? avgMs,
        int totalChecks,
        int? expected)
    {
        var actual = DashboardMetricsCalculator.CalculateAverageResponseTimeMs(avgMs, totalChecks);
        Assert.Equal(expected, actual);
    }

    private static IncidentLifecycleCoordinator CreateCoordinator(INotificationDispatcher dispatcher) =>
        new(dispatcher, NullLogger<IncidentLifecycleCoordinator>.Instance);

    private static DomainMonitor CreateMonitor() =>
        DomainMonitor.Create(
            Guid.CreateVersion7(),
            "Checkout API",
            "https://checkout.example.com/health",
            HttpMethodType.GET,
            60,
            10,
            BaseTime);

    private static MonitorCheckExecutionResult FailResult(int statusCode, DateTimeOffset at) =>
        new(IsSuccess: false, StatusCode: statusCode, ResponseTimeMs: 120, ErrorMessage: $"HTTP {statusCode}", CheckedAt: at);

    private static MonitorCheckExecutionResult SuccessResult(int statusCode, DateTimeOffset at) =>
        new(IsSuccess: true, StatusCode: statusCode, ResponseTimeMs: 45, ErrorMessage: null, CheckedAt: at);

    private sealed class RecordingNotificationDispatcher : INotificationDispatcher
    {
        public List<IncidentNotificationPayload> OpenedNotifications { get; } = [];
        public List<IncidentNotificationPayload> ResolvedNotifications { get; } = [];

        public Task NotifyIncidentOpenedAsync(IncidentNotificationPayload payload, CancellationToken cancellationToken = default)
        {
            OpenedNotifications.Add(payload);
            return Task.CompletedTask;
        }

        public Task NotifyIncidentResolvedAsync(IncidentNotificationPayload payload, CancellationToken cancellationToken = default)
        {
            ResolvedNotifications.Add(payload);
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingNotificationDispatcher : INotificationDispatcher
    {
        public Task NotifyIncidentOpenedAsync(IncidentNotificationPayload payload, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Simulated SMTP outage");

        public Task NotifyIncidentResolvedAsync(IncidentNotificationPayload payload, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Simulated webhook timeout");
    }
}
