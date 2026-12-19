using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenPulse.Application;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Common.Models;
using OpenPulse.Application.Features.Auth.DTOs;
using OpenPulse.Application.Features.Dashboard.DTOs;
using OpenPulse.Application.Features.Incidents.DTOs;
using OpenPulse.Application.Features.Monitoring;
using OpenPulse.Application.Features.Monitors.DTOs;
using OpenPulse.Domain.Entities;
using OpenPulse.Domain.Enums;
using OpenPulse.Infrastructure;
using OpenPulse.Infrastructure.Monitoring;
using OpenPulse.Infrastructure.Persistence;
using OpenPulse.IntegrationTests.Api;
using OpenPulse.IntegrationTests.Persistence;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.IntegrationTests.Incidents;

public sealed class IncidentAndDashboardIntegrationTests(
    PostgreSqlContainerFixture dbFixture,
    OpenPulseApiFactory apiFactory)
    : IClassFixture<PostgreSqlContainerFixture>, IClassFixture<OpenPulseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task WorkerPipeline_ThreeFailuresOpenOneIncident_FourthDoesNotDuplicate_And200Resolves()
    {
        var now = DateTimeOffset.UtcNow;
        var user = User.Create($"inc-worker-{Guid.NewGuid():N}@example.com", "hash", "Incident Worker User", now);
        var monitor = DomainMonitor.Create(
            user.Id,
            "Orders API",
            "https://orders.example.com/health",
            HttpMethodType.GET,
            intervalSeconds: 60,
            timeoutSeconds: 10,
            utcNow: now.AddMinutes(-10));

        await using (var seedContext = dbFixture.CreateDbContext())
        {
            seedContext.Users.Add(user);
            seedContext.Monitors.Add(monitor);
            await seedContext.SaveChangesAsync();
        }

        // Scripted sequence: 4 consecutive 503 failures followed by 1 recovery 200 OK.
        var scriptedStatuses = new Queue<HttpStatusCode>([
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.OK
        ]);

        var notificationSpy = new SpyNotificationDispatcher();
        var stubHandler = new SequencedHttpHandler(() => new HttpResponseMessage(scriptedStatuses.Dequeue()));

        await using var serviceProvider = BuildWorkerServiceProvider(
            dbFixture.ConnectionString,
            stubHandler,
            notificationSpy);

        var runner = serviceProvider.GetRequiredService<IMonitoringCycleRunner>();

        // Cycle 1 & 2: 2 failures -> 0 incidents opened
        await MakeMonitorDueAsync(monitor.Id);
        var cycle1 = await runner.RunOnceAsync(batchSize: 10, maxConcurrency: 2);
        Assert.Equal(0, cycle1.IncidentsOpenedCount);

        await MakeMonitorDueAsync(monitor.Id);
        var cycle2 = await runner.RunOnceAsync(batchSize: 10, maxConcurrency: 2);
        Assert.Equal(0, cycle2.IncidentsOpenedCount);

        await using (var checkCtx = dbFixture.CreateDbContext())
        {
            Assert.Equal(0, await checkCtx.Incidents.CountAsync(i => i.MonitorId == monitor.Id));
        }

        // Cycle 3: 3rd consecutive failure -> opens exactly 1 Open incident + dispatches Opened notification once
        await MakeMonitorDueAsync(monitor.Id);
        var cycle3 = await runner.RunOnceAsync(batchSize: 10, maxConcurrency: 2);
        Assert.Equal(1, cycle3.IncidentsOpenedCount);
        Assert.Single(notificationSpy.Opened);

        // Cycle 4: 4th consecutive failure -> still 1 Open incident, failure_count = 4, no duplicate notification
        await MakeMonitorDueAsync(monitor.Id);
        var cycle4 = await runner.RunOnceAsync(batchSize: 10, maxConcurrency: 2);
        Assert.Equal(0, cycle4.IncidentsOpenedCount);
        Assert.Single(notificationSpy.Opened);

        await using (var midCtx = dbFixture.CreateDbContext())
        {
            var openIncident = await midCtx.Incidents.AsNoTracking().SingleAsync(i => i.MonitorId == monitor.Id);
            Assert.Equal(IncidentStatus.Open, openIncident.Status);
            Assert.Equal(4, openIncident.FailureCount);
            Assert.Null(openIncident.ResolvedAt);
        }

        // Cycle 5: 200 OK -> auto-resolves incident with ResolvedAt + resets consecutive_failures + dispatches Resolved notification once
        await MakeMonitorDueAsync(monitor.Id);
        var cycle5 = await runner.RunOnceAsync(batchSize: 10, maxConcurrency: 2);
        Assert.Equal(1, cycle5.IncidentsResolvedCount);
        Assert.Single(notificationSpy.Resolved);

        await using var finalCtx = dbFixture.CreateDbContext();
        var finalMonitor = await finalCtx.Monitors.AsNoTracking().SingleAsync(m => m.Id == monitor.Id);
        var resolvedIncident = await finalCtx.Incidents.AsNoTracking().SingleAsync(i => i.MonitorId == monitor.Id);
        var checkCount = await finalCtx.MonitorChecks.CountAsync(c => c.MonitorId == monitor.Id);

        Assert.Equal(MonitorStatus.Up, finalMonitor.Status);
        Assert.Equal(0, finalMonitor.ConsecutiveFailures);
        Assert.Equal(5, checkCount);
        Assert.Equal(IncidentStatus.Resolved, resolvedIncident.Status);
        Assert.NotNull(resolvedIncident.ResolvedAt);
        Assert.True(resolvedIncident.ResolvedAt >= resolvedIncident.StartedAt);
    }

    [Fact]
    public async Task DashboardAndIncidentsEndpoints_ForBrandNewUser_Return200EmptyState()
    {
        using var client = await CreateAuthenticatedClientAsync("empty-dash");

        var summary = await client.GetFromJsonAsync<DashboardSummaryResponse>("/api/dashboard/summary", JsonOptions);
        Assert.NotNull(summary);
        Assert.Equal(0, summary!.TotalMonitors);
        Assert.Equal(0, summary.ActiveMonitors);
        Assert.Equal(0, summary.UpCount);
        Assert.Equal(0, summary.DownCount);
        Assert.Equal(0, summary.PausedCount);
        Assert.Equal(0, summary.PendingCount);
        Assert.Equal(0, summary.ActiveIncidentsCount);
        Assert.Null(summary.Uptime24hPercent);
        Assert.Null(summary.AverageResponseTime24hMs);
        Assert.Empty(summary.RecentChecks);
        Assert.Empty(summary.RecentIncidents);

        var incidents = await client.GetFromJsonAsync<PagedResult<IncidentResponse>>("/api/incidents", JsonOptions);
        Assert.NotNull(incidents);
        Assert.Equal(0, incidents!.TotalCount);
        Assert.Empty(incidents.Items);
    }

    [Fact]
    public async Task DashboardAndIncidentsEndpoints_ReturnAccurateMetrics_AndEnforceStrictUserIdorIsolation()
    {
        using var userAClient = await CreateAuthenticatedClientAsync("dash-a");
        using var userBClient = await CreateAuthenticatedClientAsync("dash-b");

        // User A creates 3 monitors: 1 Up, 1 Down (with Open incident), 1 Paused
        var upMonitor = await CreateMonitorViaApiAsync(userAClient, "Auth API", "https://auth.example.com/health");
        var downMonitor = await CreateMonitorViaApiAsync(userAClient, "Billing API", "https://billing.example.com/health");
        var pausedMonitor = await CreateMonitorViaApiAsync(userAClient, "Legacy API", "https://legacy.example.com/health");

        var pauseResp = await userAClient.PostAsync($"/api/monitors/{pausedMonitor.Id}/pause", null);
        pauseResp.EnsureSuccessStatusCode();

        // Seed checks & incidents in PostgreSQL directly using Domain state transitions
        var now = DateTimeOffset.UtcNow;
        using (var scope = apiFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OpenPulseDbContext>();

            var trackedUp = await db.Monitors.SingleAsync(m => m.Id == upMonitor.Id);
            var upOutcome1 = trackedUp.RecordCheckResult(200, 100, null, now.AddMinutes(-5));
            var upOutcome2 = trackedUp.RecordCheckResult(200, 200, null, now.AddMinutes(-2));
            db.MonitorChecks.AddRange(upOutcome1.Check, upOutcome2.Check);

            var trackedDown = await db.Monitors.SingleAsync(m => m.Id == downMonitor.Id);
            var d1 = trackedDown.RecordCheckResult(503, 300, "HTTP 503", now.AddMinutes(-4));
            var d2 = trackedDown.RecordCheckResult(503, 300, "HTTP 503", now.AddMinutes(-3));
            var d3 = trackedDown.RecordCheckResult(503, 300, "HTTP 503", now.AddMinutes(-1));
            db.MonitorChecks.AddRange(d1.Check, d2.Check, d3.Check);
            db.Incidents.Add(d3.OpenedIncident!);

            await db.SaveChangesAsync();
        }

        // 1. User A Dashboard Summary: 3 total, 2 active, 1 Up, 1 Down, 1 Paused, 1 active incident, 2/5 = 40% uptime, avg (100+200+300+300+300)/5 = 240ms
        var summaryA = await userAClient.GetFromJsonAsync<DashboardSummaryResponse>("/api/dashboard/summary", JsonOptions);
        Assert.NotNull(summaryA);
        Assert.Equal(3, summaryA!.TotalMonitors);
        Assert.Equal(2, summaryA.ActiveMonitors);
        Assert.Equal(1, summaryA.UpCount);
        Assert.Equal(1, summaryA.DownCount);
        Assert.Equal(1, summaryA.PausedCount);
        Assert.Equal(0, summaryA.PendingCount);
        Assert.Equal(1, summaryA.ActiveIncidentsCount);
        Assert.Equal(40.00m, summaryA.Uptime24hPercent);
        Assert.Equal(240, summaryA.AverageResponseTime24hMs);
        Assert.Equal(5, summaryA.RecentChecks.Count);
        var recentIncident = Assert.Single(summaryA.RecentIncidents);
        Assert.Equal("Billing API", recentIncident.MonitorName);
        Assert.Equal("Open", recentIncident.Status);

        // 2. User A Incidents endpoints (global + per-monitor + status filter)
        var openIncidents = await userAClient.GetFromJsonAsync<PagedResult<IncidentResponse>>("/api/incidents?status=Open", JsonOptions);
        Assert.Single(openIncidents!.Items);

        var resolvedIncidents = await userAClient.GetFromJsonAsync<PagedResult<IncidentResponse>>("/api/incidents?status=Resolved", JsonOptions);
        Assert.Empty(resolvedIncidents!.Items);

        var monitorIncidents = await userAClient.GetFromJsonAsync<PagedResult<IncidentResponse>>(
            $"/api/monitors/{downMonitor.Id}/incidents",
            JsonOptions);
        Assert.Single(monitorIncidents!.Items);

        // 3. STRICT IDOR ISOLATION: User B sees ZERO of User A's incidents or metrics
        var userBIncidents = await userBClient.GetFromJsonAsync<PagedResult<IncidentResponse>>("/api/incidents", JsonOptions);
        Assert.Empty(userBIncidents!.Items);

        var userBMonitorIncidentsResponse = await userBClient.GetAsync($"/api/monitors/{downMonitor.Id}/incidents");
        Assert.Equal(HttpStatusCode.NotFound, userBMonitorIncidentsResponse.StatusCode);

        var userBSummary = await userBClient.GetFromJsonAsync<DashboardSummaryResponse>("/api/dashboard/summary", JsonOptions);
        Assert.Equal(0, userBSummary!.TotalMonitors);
        Assert.Equal(0, userBSummary.ActiveIncidentsCount);
        Assert.Empty(userBSummary.RecentChecks);
        Assert.Empty(userBSummary.RecentIncidents);
    }

    private async Task MakeMonitorDueAsync(Guid monitorId)
    {
        await using var ctx = dbFixture.CreateDbContext();
        await ctx.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE monitors SET next_check_at = NOW() - INTERVAL '1 minute', locked_until = NULL WHERE id = {monitorId};");
    }

    private static ServiceProvider BuildWorkerServiceProvider(
        string connectionString,
        HttpMessageHandler stubHandler,
        INotificationDispatcher notificationDispatcher)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString,
                ["Monitoring:MaxTransientNetworkRetries"] = "0"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
        services.AddApplication();
        services.AddInfrastructure(configuration);
        services.AddSingleton(notificationDispatcher);

        services.AddHttpClient(MonitoringClientOptions.HttpClientName, client =>
            {
                client.Timeout = Timeout.InfiniteTimeSpan;
            })
            .ConfigurePrimaryHttpMessageHandler(() => stubHandler);

        return services.BuildServiceProvider();
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(string prefix)
    {
        var client = apiFactory.CreateClient();
        var email = $"{prefix}-{Guid.NewGuid():N}@example.com";

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(email, $"User {prefix}", "StrongPass123!"));
        response.EnsureSuccessStatusCode();

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    private static async Task<MonitorResponse> CreateMonitorViaApiAsync(HttpClient client, string name, string url)
    {
        var resp = await client.PostAsJsonAsync(
            "/api/monitors",
            new CreateMonitorRequest(name, url, "GET", 60, 10));
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<MonitorResponse>(JsonOptions))!;
    }

    private sealed class SequencedHttpHandler(Func<HttpResponseMessage> factory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(factory());
    }

    private sealed class SpyNotificationDispatcher : INotificationDispatcher
    {
        public List<IncidentNotificationPayload> Opened { get; } = [];
        public List<IncidentNotificationPayload> Resolved { get; } = [];

        public Task NotifyIncidentOpenedAsync(IncidentNotificationPayload payload, CancellationToken cancellationToken = default)
        {
            Opened.Add(payload);
            return Task.CompletedTask;
        }

        public Task NotifyIncidentResolvedAsync(IncidentNotificationPayload payload, CancellationToken cancellationToken = default)
        {
            Resolved.Add(payload);
            return Task.CompletedTask;
        }
    }
}
