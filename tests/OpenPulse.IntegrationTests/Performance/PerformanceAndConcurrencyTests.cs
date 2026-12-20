using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using OpenPulse.Application;
using OpenPulse.Application.Common.Models;
using OpenPulse.Application.Features.Auth.DTOs;
using OpenPulse.Application.Features.Dashboard.DTOs;
using OpenPulse.Application.Features.Monitoring;
using OpenPulse.Application.Features.Monitors.DTOs;
using OpenPulse.Domain.Entities;
using OpenPulse.Domain.Enums;
using OpenPulse.Infrastructure;
using OpenPulse.Infrastructure.Monitoring;
using OpenPulse.Infrastructure.Persistence;
using OpenPulse.IntegrationTests.Api;
using OpenPulse.IntegrationTests.Persistence;
using Xunit.Abstractions;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.IntegrationTests.Performance;

/// <summary>
/// Stage 8 reproducible local performance & concurrency verification suite against real
/// Testcontainers PostgreSQL 17. All timings are measured locally with zero fabricated metrics.
/// </summary>
public sealed class PerformanceAndConcurrencyTests(
    PostgreSqlContainerFixture dbFixture,
    OpenPulseApiFactory apiFactory,
    ITestOutputHelper output)
    : IClassFixture<PostgreSqlContainerFixture>, IClassFixture<OpenPulseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task WorkerCycle_50DueMonitorsWithMaxConcurrency10_StaysBoundedAndPersistsAllChecks()
    {
        const int totalMonitors = 50;
        const int maxConcurrency = 10;

        var now = DateTimeOffset.UtcNow;
        var user = User.Create($"perf-worker-{Guid.NewGuid():N}@example.com", "hash", "Perf Worker User", now);
        var monitors = Enumerable.Range(1, totalMonitors)
            .Select(i => DomainMonitor.Create(
                user.Id,
                $"Perf Monitor {i:D2}",
                $"https://service-{i:D2}.example.com/health",
                HttpMethodType.GET,
                intervalSeconds: 60,
                timeoutSeconds: 10,
                utcNow: now.AddMinutes(-5)))
            .ToList();

        await using (var seedDb = dbFixture.CreateDbContext())
        {
            seedDb.Users.Add(user);
            seedDb.Monitors.AddRange(monitors);
            await seedDb.SaveChangesAsync();
        }

        var currentInFlight = 0;
        var peakInFlight = 0;

        var stubHandler = new ConcurrencyTrackingHttpHandler(async (_, ct) =>
        {
            var active = Interlocked.Increment(ref currentInFlight);
            UpdatePeak(ref peakInFlight, active);
            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(25), ct);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }
            finally
            {
                Interlocked.Decrement(ref currentInFlight);
            }
        });

        await using var provider = BuildWorkerServiceProvider(dbFixture.ConnectionString, stubHandler);
        var runner = provider.GetRequiredService<IMonitoringCycleRunner>();

        var stopwatch = Stopwatch.StartNew();
        var summary = await runner.RunOnceAsync(batchSize: totalMonitors, maxConcurrency: maxConcurrency);
        stopwatch.Stop();

        Assert.Equal(totalMonitors, summary.ClaimedCount);
        Assert.Equal(totalMonitors, summary.SucceededCount);
        Assert.Equal(0, summary.FailedCount);
        Assert.Equal(0, summary.IncidentsOpenedCount);
        Assert.InRange(peakInFlight, 2, maxConcurrency);

        var monitorIds = monitors.Select(m => m.Id).ToHashSet();
        await using (var verifyDb = dbFixture.CreateDbContext())
        {
            var persistedChecksCount = await verifyDb.MonitorChecks
                .CountAsync(c => monitorIds.Contains(c.MonitorId));
            var openIncidentsCount = await verifyDb.Incidents
                .CountAsync(i => monitorIds.Contains(i.MonitorId));

            Assert.Equal(totalMonitors, persistedChecksCount);
            Assert.Equal(0, openIncidentsCount);
        }

        output.WriteLine(
            $"[PERF-WORKER] 50 due monitors | MaxConcurrency={maxConcurrency} | ObservedPeakConcurrency={peakInFlight} | TotalCycleMs={stopwatch.ElapsedMilliseconds}ms | PersistedChecks=50");
    }

    [Fact]
    public async Task ApiDashboardAndCheckHistory_With20MonitorsAnd1200Checks_MeetsLatencyTargetsAndUsesIndex()
    {
        const int monitorCount = 20;
        const int checksPerMonitor = 60; // 20 * 60 = 1,200 MonitorChecks rows

        using var authClient = apiFactory.CreateClient();
        var email = $"perf-api-{Guid.NewGuid():N}@example.com";
        var registerRes = await authClient.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(email, "Perf API User", "StrongPass123!"));
        Assert.Equal(HttpStatusCode.Created, registerRes.StatusCode);
        var auth = (await registerRes.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions))!;

        using var client = apiFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        Guid targetMonitorId;
        await using (var scope = apiFactory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OpenPulseDbContext>();
            var now = DateTimeOffset.UtcNow;

            var seededMonitors = new List<DomainMonitor>(monitorCount);
            var seededChecks = new List<MonitorCheck>(monitorCount * checksPerMonitor);

            for (var m = 0; m < monitorCount; m++)
            {
                var monitor = DomainMonitor.Create(
                    auth.User.Id,
                    $"API Target {m + 1:D2}",
                    $"https://target-{m + 1:D2}.example.com/health",
                    HttpMethodType.GET,
                    intervalSeconds: 60,
                    timeoutSeconds: 10,
                    utcNow: now.AddHours(-24));

                monitor.RecordProbeMeasurement(statusCode: 200, responseTimeMs: 75, errorMessage: null, checkedAt: now.AddMinutes(-1));
                seededMonitors.Add(monitor);

                for (var c = 0; c < checksPerMonitor - 1; c++)
                {
                    var isUp = c % 25 != 0; // ~96% uptime
                    var statusCode = isUp ? 200 : 503;
                    var latencyMs = 45 + ((m * 7 + c * 3) % 180);
                    seededChecks.Add(MonitorCheck.Create(
                        monitor.Id,
                        statusCode,
                        latencyMs,
                        isUp ? null : "HTTP 503 Service Unavailable",
                        now.AddMinutes(-(c + 2) * 20)));
                }
            }

            targetMonitorId = seededMonitors[0].Id;

            db.Monitors.AddRange(seededMonitors);
            db.MonitorChecks.AddRange(seededChecks);
            db.Incidents.Add(Incident.Open(seededMonitors[1].Id, now.AddMinutes(-15), 3, "HTTP 503 Service Unavailable"));
            await db.SaveChangesAsync();

            // Verify PostgreSQL planner uses our composite index on monitor_checks(monitor_id, checked_at DESC)
            await db.Database.ExecuteSqlRawAsync("ANALYZE monitor_checks;");
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
            {
                await connection.OpenAsync();
            }

            await using var explainCmd = new NpgsqlCommand(
                "EXPLAIN (FORMAT TEXT) SELECT id, is_up, status_code, response_time_ms, checked_at FROM monitor_checks WHERE monitor_id = @monitorId ORDER BY checked_at DESC LIMIT 20;",
                connection);
            explainCmd.Parameters.AddWithValue("monitorId", targetMonitorId);

            var planLines = new List<string>();
            await using (var reader = await explainCmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    planLines.Add(reader.GetString(0));
                }
            }

            var planText = string.Join(Environment.NewLine, planLines);
            Assert.Contains("ix_monitor_checks_monitor_id_checked_at", planText, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Index Scan", planText, StringComparison.OrdinalIgnoreCase);
            output.WriteLine($"[EXPLAIN-PLAN] {planText}");
        }

        // Warmup request to exclude one-time EF query compilation overhead from steady-state measurements
        var warmupDashboard = await client.GetFromJsonAsync<DashboardSummaryResponse>("/api/dashboard/summary", JsonOptions);
        Assert.NotNull(warmupDashboard);
        Assert.Equal(monitorCount, warmupDashboard!.TotalMonitors);

        var warmupChecks = await client.GetFromJsonAsync<PagedResult<MonitorCheckResponse>>(
            $"/api/monitors/{targetMonitorId}/checks?page=1&pageSize=20",
            JsonOptions);
        Assert.NotNull(warmupChecks);
        Assert.Equal(checksPerMonitor, warmupChecks!.TotalCount);

        // Timed steady-state measurements (5 iterations each)
        var dashboardTimings = new List<double>();
        var checksTimings = new List<double>();

        for (var i = 0; i < 5; i++)
        {
            var sw = Stopwatch.StartNew();
            var res = await client.GetAsync("/api/dashboard/summary");
            sw.Stop();
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            dashboardTimings.Add(sw.Elapsed.TotalMilliseconds);

            sw.Restart();
            var checksRes = await client.GetAsync($"/api/monitors/{targetMonitorId}/checks?page=1&pageSize=20");
            sw.Stop();
            Assert.Equal(HttpStatusCode.OK, checksRes.StatusCode);
            checksTimings.Add(sw.Elapsed.TotalMilliseconds);
        }

        var avgDashboardMs = dashboardTimings.Average();
        var maxDashboardMs = dashboardTimings.Max();
        var avgChecksMs = checksTimings.Average();
        var maxChecksMs = checksTimings.Max();

        // Conservative non-flaky local Testcontainers ceiling; actual ms reported directly in test output
        Assert.True(avgDashboardMs < 2000, $"Dashboard summary avg latency too high: {avgDashboardMs:F2} ms");
        Assert.True(avgChecksMs < 2000, $"Paginated check history avg latency too high: {avgChecksMs:F2} ms");

        output.WriteLine(
            $"[PERF-API] Dataset: {monitorCount} monitors, {monitorCount * checksPerMonitor} checks | DashboardSummary avg={avgDashboardMs:F2}ms max={maxDashboardMs:F2}ms | ChecksPage avg={avgChecksMs:F2}ms max={maxChecksMs:F2}ms");
    }

    private static void UpdatePeak(ref int peak, int current)
    {
        int snapshot;
        while ((snapshot = Volatile.Read(ref peak)) < current)
        {
            if (Interlocked.CompareExchange(ref peak, current, snapshot) == snapshot)
            {
                break;
            }
        }
    }

    private static ServiceProvider BuildWorkerServiceProvider(
        string connectionString,
        HttpMessageHandler handler)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString,
                ["Monitoring:AllowPrivateNetworkTargets"] = "false",
                ["Monitoring:MaxTransientNetworkRetries"] = "0"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddApplication();
        services.AddInfrastructure(config);

        services.AddHttpClient(MonitoringClientOptions.HttpClientName, client =>
            {
                client.Timeout = Timeout.InfiniteTimeSpan;
            })
            .ConfigurePrimaryHttpMessageHandler(() => handler);

        return services.BuildServiceProvider();
    }

    private sealed class ConcurrencyTrackingHttpHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => responder(request, cancellationToken);
    }
}
