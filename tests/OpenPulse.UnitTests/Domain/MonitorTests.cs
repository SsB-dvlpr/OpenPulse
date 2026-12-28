using OpenPulse.Domain.Common;
using OpenPulse.Domain.Enums;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.UnitTests.Domain;

public sealed class MonitorTests
{
    private static readonly Guid OwnerId = Guid.CreateVersion7();
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_NormalizesOnlyTheUrlSchemeForPersistence()
    {
        var monitor = DomainMonitor.Create(OwnerId, "Example", "HTTPS://example.com/Health?Key=Aa",
            HttpMethodType.GET, 60, 10, FixedNow);
        Assert.Equal("https://example.com/Health?Key=Aa", monitor.Url);
    }

    [Theory]
    [InlineData(HttpMethodType.GET, 60, 1)]
    [InlineData(HttpMethodType.HEAD, 300, 10)]
    [InlineData(HttpMethodType.GET, 86400, 30)]
    public void Create_WithValidParameters_StartsPendingAndActive(
        HttpMethodType method,
        int intervalSeconds,
        int timeoutSeconds)
    {
        var monitor = DomainMonitor.Create(
            OwnerId,
            "Payments Health",
            "https://api.example.com/health",
            method,
            intervalSeconds,
            timeoutSeconds,
            FixedNow);

        Assert.NotEqual(Guid.Empty, monitor.Id);
        Assert.Equal(OwnerId, monitor.UserId);
        Assert.Equal(method, monitor.HttpMethod);
        Assert.Equal(intervalSeconds, monitor.IntervalSeconds);
        Assert.Equal(timeoutSeconds, monitor.TimeoutSeconds);
        Assert.Equal(MonitorStatus.Pending, monitor.Status);
        Assert.True(monitor.IsActive);
        Assert.Equal(0, monitor.ConsecutiveFailures);
        Assert.Null(monitor.LastCheckedAt);
        Assert.Equal(FixedNow, monitor.NextCheckAt);
    }

    [Theory]
    [InlineData(-10)]
    [InlineData(0)]
    [InlineData(59)]
    [InlineData(86401)]
    public void Create_WithInvalidInterval_ThrowsDomainException(int invalidInterval)
    {
        Assert.Throws<DomainException>(() =>
            DomainMonitor.Create(
                OwnerId,
                "API",
                "https://api.example.com/health",
                HttpMethodType.GET,
                invalidInterval,
                10,
                FixedNow));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(31)]
    public void Create_WithInvalidTimeout_ThrowsDomainException(int invalidTimeout)
    {
        Assert.Throws<DomainException>(() =>
            DomainMonitor.Create(
                OwnerId,
                "API",
                "https://api.example.com/health",
                HttpMethodType.GET,
                60,
                invalidTimeout,
                FixedNow));
    }

    [Fact]
    public void Create_WithUnsupportedHttpMethod_ThrowsDomainException()
    {
        var unsupportedMethod = (HttpMethodType)99;

        Assert.Throws<DomainException>(() =>
            DomainMonitor.Create(
                OwnerId,
                "API",
                "https://api.example.com/health",
                unsupportedMethod,
                60,
                10,
                FixedNow));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-url")]
    [InlineData("ftp://example.com/file")]
    [InlineData("file:///etc/passwd")]
    public void Create_WithInvalidUrlScheme_ThrowsDomainException(string invalidUrl)
    {
        Assert.Throws<DomainException>(() =>
            DomainMonitor.Create(
                OwnerId,
                "API",
                invalidUrl,
                HttpMethodType.GET,
                60,
                10,
                FixedNow));
    }

    [Fact]
    public void PauseAndResume_TransitionStateIdempotently()
    {
        var monitor = DomainMonitor.Create(
            OwnerId,
            "Orders API",
            "https://api.example.com/orders",
            HttpMethodType.GET,
            60,
            10,
            FixedNow);

        var pauseTime = FixedNow.AddMinutes(5);
        monitor.Pause(pauseTime);
        Assert.False(monitor.IsActive);
        Assert.Equal(MonitorStatus.Paused, monitor.Status);
        Assert.Equal(pauseTime, monitor.UpdatedAt);

        // Pausing again is idempotent and does not alter UpdatedAt.
        monitor.Pause(pauseTime.AddMinutes(1));
        Assert.Equal(pauseTime, monitor.UpdatedAt);

        var resumeTime = FixedNow.AddMinutes(10);
        monitor.Resume(resumeTime);
        Assert.True(monitor.IsActive);
        Assert.Equal(MonitorStatus.Pending, monitor.Status);
        Assert.Equal(resumeTime, monitor.NextCheckAt);
        Assert.Equal(resumeTime, monitor.UpdatedAt);

        // Resuming an already-active monitor is idempotent.
        monitor.Resume(resumeTime.AddMinutes(1));
        Assert.Equal(resumeTime, monitor.UpdatedAt);
    }
}
