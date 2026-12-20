using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenPulse.Application.Common.Models;
using OpenPulse.Application.Features.Auth.DTOs;
using OpenPulse.Application.Features.Dashboard.DTOs;
using OpenPulse.Application.Features.Incidents.DTOs;
using OpenPulse.Application.Features.Monitors.DTOs;
using OpenPulse.Domain.Entities;
using OpenPulse.Domain.Enums;
using OpenPulse.Infrastructure.Persistence;
using OpenPulse.IntegrationTests.Api;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.IntegrationTests.Security;

/// <summary>
/// Stage 8 Security Integration Suite verifying:
/// - 401 enforcement (missing, tampered, and expired JWTs) on EVERY protected route
/// - Complete cross-user IDOR isolation across monitors, checks, incidents, and dashboard summary
/// - API-level SSRF payload rejection on POST and PUT monitor endpoints
/// - Defensive HTTP security headers across success and error responses
/// - Startup fail-fast enforcement when Jwt:SigningKey is missing or shorter than 32 bytes
/// </summary>
public sealed class SecurityHardeningIntegrationTests(OpenPulseApiFactory factory)
    : IClassFixture<OpenPulseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task ProtectedEndpoints_RejectMissingTamperedAndExpiredJwtsWith401()
    {
        var sampleId = Guid.CreateVersion7();
        var protectedRequests = new Func<HttpRequestMessage>[]
        {
            () => new HttpRequestMessage(HttpMethod.Get, "/api/auth/me"),
            () => new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout"),
            () => new HttpRequestMessage(HttpMethod.Get, "/api/monitors"),
            () => new HttpRequestMessage(HttpMethod.Post, "/api/monitors")
            {
                Content = JsonContent.Create(new CreateMonitorRequest("Test", "https://api.example.com", "GET", 60, 10))
            },
            () => new HttpRequestMessage(HttpMethod.Get, $"/api/monitors/{sampleId}"),
            () => new HttpRequestMessage(HttpMethod.Put, $"/api/monitors/{sampleId}")
            {
                Content = JsonContent.Create(new UpdateMonitorRequest("Test", "https://api.example.com", "GET", 60, 10))
            },
            () => new HttpRequestMessage(HttpMethod.Delete, $"/api/monitors/{sampleId}"),
            () => new HttpRequestMessage(HttpMethod.Post, $"/api/monitors/{sampleId}/pause"),
            () => new HttpRequestMessage(HttpMethod.Post, $"/api/monitors/{sampleId}/resume"),
            () => new HttpRequestMessage(HttpMethod.Get, $"/api/monitors/{sampleId}/checks"),
            () => new HttpRequestMessage(HttpMethod.Get, $"/api/monitors/{sampleId}/incidents"),
            () => new HttpRequestMessage(HttpMethod.Get, "/api/incidents"),
            () => new HttpRequestMessage(HttpMethod.Get, "/api/dashboard/summary")
        };

        var tamperedJwt = CreateJwt(
            signingKey: "Completely_Different_Attacker_Signing_Key_Of_At_Least_32_Bytes!!",
            expiresAt: DateTime.UtcNow.AddMinutes(15));

        var expiredJwt = CreateJwt(
            signingKey: OpenPulseApiFactory.TestJwtSigningKey,
            expiresAt: DateTime.UtcNow.AddMinutes(-5));

        using var client = factory.CreateClient();

        foreach (var createRequest in protectedRequests)
        {
            // 1. Missing Authorization header
            using (var req = createRequest())
            using (var res = await client.SendAsync(req))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
            }

            // 2. Tampered signature JWT
            using (var req = createRequest())
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tamperedJwt);
                using var res = await client.SendAsync(req);
                Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
            }

            // 3. Expired JWT (past clock skew)
            using (var req = createRequest())
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", expiredJwt);
                using var res = await client.SendAsync(req);
                Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
            }
        }
    }

    [Fact]
    public async Task CrossUserIdorMatrix_UserBCannotAccessOrMutateAnyResourceOwnedByUserA()
    {
        var userA = await RegisterAsync($"idor-a-{Guid.NewGuid():N}@example.com", "Owner A");
        var userB = await RegisterAsync($"idor-b-{Guid.NewGuid():N}@example.com", "Attacker B");

        using var clientA = CreateAuthorizedClient(userA.AccessToken);
        using var clientB = CreateAuthorizedClient(userB.AccessToken);

        // User A creates a monitor
        var createRes = await clientA.PostAsJsonAsync(
            "/api/monitors",
            new CreateMonitorRequest("User A Core API", "https://core.example.com/health", "GET", 60, 10));
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var monitorA = (await createRes.Content.ReadFromJsonAsync<MonitorResponse>(JsonOptions))!;

        // Seed check history + an open incident for User A's monitor directly in PostgreSQL
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OpenPulseDbContext>();
            var now = DateTimeOffset.UtcNow;

            db.MonitorChecks.Add(MonitorCheck.Create(monitorA.Id, 503, 210, "HTTP 503", now.AddMinutes(-3)));
            db.MonitorChecks.Add(MonitorCheck.Create(monitorA.Id, 503, 195, "HTTP 503", now.AddMinutes(-2)));
            db.MonitorChecks.Add(MonitorCheck.Create(monitorA.Id, 503, 205, "HTTP 503", now.AddMinutes(-1)));
            db.Incidents.Add(Incident.Open(monitorA.Id, now.AddMinutes(-1), 3, "HTTP 503 Service Unavailable"));
            await db.SaveChangesAsync();
        }

        // User B attempts direct object access on every monitor-scoped endpoint -> ALL must return 404 Not Found
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/monitors/{monitorA.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PutAsJsonAsync($"/api/monitors/{monitorA.Id}",
            new UpdateMonitorRequest("Hijacked", "https://evil.example.com", "HEAD", 60, 10))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PostAsync($"/api/monitors/{monitorA.Id}/pause", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PostAsync($"/api/monitors/{monitorA.Id}/resume", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/monitors/{monitorA.Id}/checks")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/monitors/{monitorA.Id}/incidents")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.DeleteAsync($"/api/monitors/{monitorA.Id}")).StatusCode);

        // User B's collection and aggregate endpoints must expose ZERO data from User A
        var bMonitors = await clientB.GetFromJsonAsync<PagedResult<MonitorResponse>>("/api/monitors", JsonOptions);
        Assert.NotNull(bMonitors);
        Assert.Empty(bMonitors!.Items);

        var bIncidents = await clientB.GetFromJsonAsync<PagedResult<IncidentResponse>>("/api/incidents", JsonOptions);
        Assert.NotNull(bIncidents);
        Assert.Empty(bIncidents!.Items);

        var bIncidentsFiltered = await clientB.GetFromJsonAsync<PagedResult<IncidentResponse>>(
            $"/api/incidents?monitorId={monitorA.Id}",
            JsonOptions);
        Assert.NotNull(bIncidentsFiltered);
        Assert.Empty(bIncidentsFiltered!.Items);

        var bDashboard = await clientB.GetFromJsonAsync<DashboardSummaryResponse>("/api/dashboard/summary", JsonOptions);
        Assert.NotNull(bDashboard);
        Assert.Equal(0, bDashboard!.TotalMonitors);
        Assert.Equal(0, bDashboard.ActiveIncidentsCount);
        Assert.Empty(bDashboard.RecentChecks);
        Assert.Empty(bDashboard.RecentIncidents);

        // Confirm User A's monitor is still intact and untouched
        var aMonitorCheck = await clientA.GetFromJsonAsync<MonitorDetailResponse>($"/api/monitors/{monitorA.Id}", JsonOptions);
        Assert.NotNull(aMonitorCheck);
        Assert.Equal("User A Core API", aMonitorCheck!.Name);
    }

    [Theory]
    [InlineData("http://localhost:5000/health")]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://127.0.0.2/")]
    [InlineData("http://0.0.0.0/")]
    [InlineData("http://[::1]/")]
    [InlineData("http://[::ffff:127.0.0.1]/")]
    [InlineData("http://[::ffff:169.254.169.254]/latest/meta-data/")]
    [InlineData("http://10.0.0.5/")]
    [InlineData("http://172.16.0.1/")]
    [InlineData("http://192.168.1.10/")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://100.64.0.1/")]
    [InlineData("http://[fe80::1]/")]
    [InlineData("http://[fc00::1]/")]
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://example.com")]
    [InlineData("gopher://127.0.0.1:6379")]
    public async Task MonitorCreateAndUpdate_RejectSsrfPayloadsWith400ProblemDetails(string ssrfUrl)
    {
        var auth = await RegisterAsync($"ssrf-{Guid.NewGuid():N}@example.com", "SSRF Tester");
        using var client = CreateAuthorizedClient(auth.AccessToken);

        // 1. POST /api/monitors rejects SSRF URL
        var createRes = await client.PostAsJsonAsync(
            "/api/monitors",
            new CreateMonitorRequest("SSRF Attempt", ssrfUrl, "GET", 60, 10));

        Assert.Equal(HttpStatusCode.BadRequest, createRes.StatusCode);
        Assert.Equal("application/problem+json", createRes.Content.Headers.ContentType?.MediaType);

        // 2. PUT /api/monitors/{id} rejects updating a valid monitor to an SSRF URL
        var validRes = await client.PostAsJsonAsync(
            "/api/monitors",
            new CreateMonitorRequest("Valid Target", "https://api.example.com/health", "GET", 60, 10));
        Assert.Equal(HttpStatusCode.Created, validRes.StatusCode);
        var monitor = (await validRes.Content.ReadFromJsonAsync<MonitorResponse>(JsonOptions))!;

        var updateRes = await client.PutAsJsonAsync(
            $"/api/monitors/{monitor.Id}",
            new UpdateMonitorRequest("Updated SSRF Attempt", ssrfUrl, "GET", 60, 10));

        Assert.Equal(HttpStatusCode.BadRequest, updateRes.StatusCode);
        Assert.Equal("application/problem+json", updateRes.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task SecurityHeadersMiddleware_EmitsDefensiveHeadersOnSuccessAndErrorResponses()
    {
        using var client = factory.CreateClient();

        // Success response (/health/live)
        using var okRes = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);
        AssertSecurityHeadersPresent(okRes);

        // Error response (401 Unauthorized)
        using var unauthRes = await client.GetAsync("/api/monitors");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthRes.StatusCode);
        AssertSecurityHeadersPresent(unauthRes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("too-short-secret-key")]
    public void ApiStartup_FailsFastWhenJwtSigningKeyIsMissingOrWeak(string invalidKey)
    {
        var exception = Assert.ThrowsAny<Exception>(() =>
        {
            using var weakFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:SigningKey"] = invalidKey,
                        ["JWT_SIGNING_KEY"] = invalidKey
                    });
                });
            });

            _ = weakFactory.Services;
        });

        Assert.True(
            exception is OptionsValidationException ||
            exception.InnerException is OptionsValidationException ||
            exception is InvalidOperationException,
            $"Expected startup options validation failure, got {exception.GetType().Name}: {exception.Message}");
    }

    private static void AssertSecurityHeadersPresent(HttpResponseMessage response)
    {
        Assert.True(response.Headers.TryGetValues("X-Content-Type-Options", out var contentTypeOptions));
        Assert.Contains("nosniff", contentTypeOptions);

        Assert.True(response.Headers.TryGetValues("X-Frame-Options", out var frameOptions));
        Assert.Contains("DENY", frameOptions);

        Assert.True(response.Headers.TryGetValues("Referrer-Policy", out var referrerPolicy));
        Assert.Contains("no-referrer", referrerPolicy);

        Assert.True(response.Headers.TryGetValues("Permissions-Policy", out var permissionsPolicy));
        Assert.Contains(permissionsPolicy, value => value.Contains("camera=()", StringComparison.Ordinal));
    }

    private async Task<AuthResponse> RegisterAsync(string email, string displayName)
    {
        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(email, displayName, "StrongPass123!"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions))!;
    }

    private HttpClient CreateAuthorizedClient(string accessToken)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private static string CreateJwt(string signingKey, DateTime expiresAt)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: "OpenPulse.Api.Tests",
            audience: "OpenPulse.Client.Tests",
            claims: [new Claim("sub", Guid.CreateVersion7().ToString())],
            notBefore: expiresAt.AddMinutes(-15),
            expires: expiresAt,
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
