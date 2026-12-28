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

namespace OpenPulse.IntegrationTests.Worker;

public sealed class MonitoringEngineIntegrationTests(
    PostgreSqlContainerFixture dbFixture,
    OpenPulseApiFactory apiFactory)
    : IClassFixture<PostgreSqlContainerFixture>, IClassFixture<OpenPulseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Scheduler_LeasesOnlyAvailableSlots_AndDiscardsResultsAfterTargetChange()
    {
        var now = DateTimeOffset.UtcNow.AddHours(-1);
        var user = User.Create($"slots-{Guid.NewGuid():N}@example.com", "hash", "Slots", now);
        var first = DomainMonitor.Create(user.Id, "First", "https://first.example.com", HttpMethodType.GET, 60, 10, now);
        var second = DomainMonitor.Create(user.Id, "Second", "https://second.example.com", HttpMethodType.GET, 60, 10, now.AddMinutes(1));
        await using var db = dbFixture.CreateDbContext();
        db.Users.Add(user);
        db.Monitors.AddRange(first, second);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        int? leasedDuringFirstRequest = null;
        var handler = new StubWorkerHttpHandler(async (request, ct) =>
        {
            if (request.RequestUri!.Host == "first.example.com")
            {
                leasedDuringFirstRequest = await db.Monitors.CountAsync(m => m.UserId == user.Id && m.LockedUntil != null, ct);
                var monitor = await db.Monitors.SingleAsync(m => m.Id == first.Id, ct);
                monitor.UpdateConfiguration("Edited", "https://edited.example.com", HttpMethodType.GET, 60, 10, DateTimeOffset.UtcNow);
                await db.SaveChangesAsync(ct);
            }
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        await using var provider = BuildWorkerServiceProvider(dbFixture.ConnectionString, handler);
        var runner = provider.GetRequiredService<IMonitoringCycleRunner>();
        var summary = await runner.RunOnceAsync(batchSize: 2, maxConcurrency: 1);

        Assert.Equal(2, summary.ClaimedCount);
        Assert.Equal(1, leasedDuringFirstRequest);
        Assert.False(await db.MonitorChecks.AnyAsync(c => c.MonitorId == first.Id));
        Assert.True(await db.MonitorChecks.AnyAsync(c => c.MonitorId == second.Id && c.IsUp));
        var edited = await db.Monitors.SingleAsync(m => m.Id == first.Id);
        Assert.Null(edited.LockedUntil);
        edited.Pause(DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task SchedulerCycle_ExecutesActiveDueMonitor_PersistsCheck_AndSkipsPausedAndFutureMonitors()
    {
        var now = DateTimeOffset.UtcNow;
        var user = User.Create($"worker-{Guid.NewGuid():N}@example.com", "hash", "Worker Test User", now);

        // 1. Active & due monitor (next_check_at in the past)
        var dueMonitor = DomainMonitor.Create(
            user.Id,
            "Due Active API",
            "https://due.example.com/health",
            HttpMethodType.GET,
            intervalSeconds: 60,
            timeoutSeconds: 10,
            utcNow: now.AddMinutes(-2));

        // 2. Paused monitor (is_active = false)
        var pausedMonitor = DomainMonitor.Create(
            user.Id,
            "Paused API",
            "https://paused.example.com/health",
            HttpMethodType.GET,
            intervalSeconds: 60,
            timeoutSeconds: 10,
            utcNow: now.AddMinutes(-2));
        pausedMonitor.Pause(now.AddMinutes(-1));

        // 3. Active monitor NOT due yet (next_check_at in the future)
        var futureMonitor = DomainMonitor.Create(
            user.Id,
            "Future API",
            "https://future.example.com/health",
            HttpMethodType.GET,
            intervalSeconds: 300,
            timeoutSeconds: 10,
            utcNow: now.AddMinutes(10));

        await using (var seedContext = dbFixture.CreateDbContext())
        {
            seedContext.Users.Add(user);
            seedContext.Monitors.AddRange(dueMonitor, pausedMonitor, futureMonitor);
            await seedContext.SaveChangesAsync();
        }

        // Build isolated worker DI container with mocked HTTP handler (zero internet access).
        var stubHandler = new StubWorkerHttpHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        await using var serviceProvider = BuildWorkerServiceProvider(dbFixture.ConnectionString, stubHandler);
        var runner = serviceProvider.GetRequiredService<IMonitoringCycleRunner>();

        var summary = await runner.RunOnceAsync(batchSize: 10, maxConcurrency: 4);

        Assert.Equal(1, summary.ClaimedCount);
        Assert.Equal(1, summary.SucceededCount);
        Assert.Equal(0, summary.FailedCount);
        Assert.Equal(1, stubHandler.CallCount);

        await using var verifyContext = dbFixture.CreateDbContext();

        var dueChecks = await verifyContext.MonitorChecks
            .AsNoTracking()
            .Where(c => c.MonitorId == dueMonitor.Id)
            .ToListAsync();
        var pausedChecks = await verifyContext.MonitorChecks
            .AsNoTracking()
            .Where(c => c.MonitorId == pausedMonitor.Id)
            .ToListAsync();
        var futureChecks = await verifyContext.MonitorChecks
            .AsNoTracking()
            .Where(c => c.MonitorId == futureMonitor.Id)
            .ToListAsync();

        var check = Assert.Single(dueChecks);
        Assert.True(check.IsUp);
        Assert.Equal((short)200, check.StatusCode);
        Assert.True(check.ResponseTimeMs >= 0);
        Assert.Empty(pausedChecks);
        Assert.Empty(futureChecks);

        var updatedMonitor = await verifyContext.Monitors.AsNoTracking().SingleAsync(m => m.Id == dueMonitor.Id);
        Assert.Equal(MonitorStatus.Up, updatedMonitor.Status);
        Assert.NotNull(updatedMonitor.LastCheckedAt);
        Assert.True(updatedMonitor.NextCheckAt > now);
        Assert.Null(updatedMonitor.LockedUntil);

        // A successful first check must not open an incident.
        var incidentsCount = await verifyContext.Incidents.CountAsync(i => i.MonitorId == dueMonitor.Id);
        Assert.Equal(0, incidentsCount);
    }

    [Fact]
    public async Task LeaseStore_ConcurrentClaimCalls_PreventOverlappingChecksForSameMonitor()
    {
        var now = DateTimeOffset.UtcNow;
        var user = User.Create($"lease-{Guid.NewGuid():N}@example.com", "hash", "Lease User", now);
        var monitor = DomainMonitor.Create(
            user.Id,
            "Contended API",
            "https://contended.example.com/health",
            HttpMethodType.GET,
            intervalSeconds: 60,
            timeoutSeconds: 10,
            utcNow: now.AddMinutes(-5));

        await using (var seedContext = dbFixture.CreateDbContext())
        {
            seedContext.Users.Add(user);
            seedContext.Monitors.Add(monitor);
            await seedContext.SaveChangesAsync();
        }

        await using var ctx1 = dbFixture.CreateDbContext();
        await using var ctx2 = dbFixture.CreateDbContext();

        var store1 = new PostgreSqlMonitorLeaseStore(ctx1);
        var store2 = new PostgreSqlMonitorLeaseStore(ctx2);

        var results = await Task.WhenAll(
            store1.ClaimDueMonitorsAsync(batchSize: 10),
            store2.ClaimDueMonitorsAsync(batchSize: 10));

        var claimedForThisMonitor = results
            .SelectMany(batch => batch)
            .Count(m => m.Id == monitor.Id);

        Assert.Equal(1, claimedForThisMonitor);
    }

    [Fact]
    public async Task GetMonitorChecksEndpoint_ReturnsPaginatedHistoryForOwner_AndBlocksOtherUserIdor()
    {
        using var userAClient = await CreateAuthenticatedClientAsync("checks-a");
        using var userBClient = await CreateAuthenticatedClientAsync("checks-b");

        // User A creates a monitor via API
        var createResp = await userAClient.PostAsJsonAsync(
            "/api/monitors",
            new CreateMonitorRequest("History API", "https://history.example.com/health", "GET", 60, 10));
        createResp.EnsureSuccessStatusCode();
        var created = await createResp.Content.ReadFromJsonAsync<MonitorResponse>(JsonOptions);
        var monitorId = created!.Id;

        // Persist 3 MonitorChecks directly in PostgreSQL (simulating completed worker checks)
        var t0 = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
        using (var scope = apiFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OpenPulseDbContext>();
            db.MonitorChecks.AddRange(
                MonitorCheck.Create(monitorId, 200, 55, null, t0),
                MonitorCheck.Create(monitorId, 503, 180, "HTTP 503 Service Unavailable", t0.AddMinutes(1)),
                MonitorCheck.Create(monitorId, 200, 42, null, t0.AddMinutes(2)));
            await db.SaveChangesAsync();
        }

        // User A retrieves paginated checks (ordered newest first)
        var page1 = await userAClient.GetFromJsonAsync<PagedResult<MonitorCheckResponse>>(
            $"/api/monitors/{monitorId}/checks?page=1&pageSize=2",
            JsonOptions);

        Assert.NotNull(page1);
        Assert.Equal(3, page1!.TotalCount);
        Assert.Equal(2, page1.TotalPages);
        Assert.Equal(2, page1.Items.Count);
        Assert.True(page1.Items[0].CheckedAt > page1.Items[1].CheckedAt);
        Assert.Equal(200, page1.Items[0].StatusCode);
        Assert.Equal(503, page1.Items[1].StatusCode);

        // User A filters only Down checks
        var downOnly = await userAClient.GetFromJsonAsync<PagedResult<MonitorCheckResponse>>(
            $"/api/monitors/{monitorId}/checks?isUp=false",
            JsonOptions);
        Assert.Single(downOnly!.Items);
        Assert.False(downOnly.Items[0].IsUp);

        // Invalid date range -> 400 Bad Request ProblemDetails
        var invalidRange = await userAClient.GetAsync(
            $"/api/monitors/{monitorId}/checks?from=2026-12-20T00:00:00Z&to=2026-12-19T00:00:00Z");
        Assert.Equal(HttpStatusCode.BadRequest, invalidRange.StatusCode);
        Assert.Equal("application/problem+json", invalidRange.Content.Headers.ContentType?.MediaType);

        // IDOR check: User B requesting User A's check history -> 404 Not Found
        var idorResponse = await userBClient.GetAsync($"/api/monitors/{monitorId}/checks");
        Assert.Equal(HttpStatusCode.NotFound, idorResponse.StatusCode);
    }

    private static ServiceProvider BuildWorkerServiceProvider(
        string connectionString,
        HttpMessageHandler stubHandler)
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

        // Replace named HttpClient primary handler with deterministic stub for offline integration testing.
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

    private sealed class StubWorkerHttpHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            return responder(request, cancellationToken);
        }
    }
}
