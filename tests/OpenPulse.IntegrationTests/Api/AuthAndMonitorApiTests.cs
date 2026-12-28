using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using OpenPulse.Application.Common.Models;
using OpenPulse.Application.Features.Auth.DTOs;
using OpenPulse.Application.Features.Monitors.DTOs;

namespace OpenPulse.IntegrationTests.Api;

public sealed class AuthAndMonitorApiTests(OpenPulseApiFactory factory)
    : IClassFixture<OpenPulseApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Refresh_ConcurrentRequestsWithSameCookie_OnlyRotateOnce()
    {
        using var client = factory.CreateClient(new() { HandleCookies = false });
        var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest($"rotate-{Guid.NewGuid():N}@example.com", "Rotation Test", "StrongPass123!"));
        registration.EnsureSuccessStatusCode();
        var cookie = registration.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        client.DefaultRequestHeaders.Add("Cookie", cookie);

        var responses = await Task.WhenAll(
            client.PostAsync("/api/auth/refresh", null),
            client.PostAsync("/api/auth/refresh", null));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AuthFlow_RegisterLoginRefreshMeAndLogout_WorksEndToEnd()
    {
        using var client = factory.CreateClient();
        var email = $"auth-{Guid.NewGuid():N}@example.com";

        // 1. Register -> 201 Created + HttpOnly refresh cookie
        var registerResponse = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(email, "Ada Lovelace", "StrongPass123!"));

        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);
        Assert.True(registerResponse.Headers.TryGetValues("Set-Cookie", out var setCookies));
        var refreshCookieHeader = Assert.Single(setCookies, c => c.Contains("openpulse_refresh_token=", StringComparison.Ordinal));
        Assert.Contains("httponly", refreshCookieHeader, StringComparison.OrdinalIgnoreCase);

        var registerPayload = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(registerPayload);
        Assert.False(string.IsNullOrWhiteSpace(registerPayload!.AccessToken));
        Assert.Equal(email, registerPayload.User.Email);

        // 2. GET /api/auth/me with Bearer token -> 200 OK (no sensitive fields exposed)
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", registerPayload.AccessToken);
        var meResponse = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        var meRawJson = await meResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", meRawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refreshToken", meRawJson, StringComparison.OrdinalIgnoreCase);

        var profile = JsonSerializer.Deserialize<UserProfileResponse>(meRawJson, JsonOptions);
        Assert.Equal(registerPayload.User.Id, profile!.Id);
        Assert.Equal("Ada Lovelace", profile.DisplayName);

        // 3. Login -> 200 OK
        var loginResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email.ToUpperInvariant(), "StrongPass123!"));
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        var loginPayload = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(loginPayload);

        // 4. Refresh -> 200 OK rotates token cookie
        var refreshResponse = await client.PostAsync("/api/auth/refresh", content: null);
        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);
        var refreshedPayload = await refreshResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(refreshedPayload);
        Assert.False(string.IsNullOrWhiteSpace(refreshedPayload!.AccessToken));

        // 5. Logout -> 204 No Content revokes stored refresh token
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", refreshedPayload.AccessToken);
        var logoutResponse = await client.PostAsync("/api/auth/logout", content: null);
        Assert.Equal(HttpStatusCode.NoContent, logoutResponse.StatusCode);

        // 6. Refresh after logout -> 401 Unauthorized
        var postLogoutRefresh = await client.PostAsync("/api/auth/refresh", content: null);
        Assert.Equal(HttpStatusCode.Unauthorized, postLogoutRefresh.StatusCode);
    }

    [Fact]
    public async Task AuthFlow_DuplicateEmailAndInvalidCredentials_ReturnProblemDetails()
    {
        using var client = factory.CreateClient();
        var email = $"dup-{Guid.NewGuid():N}@example.com";

        var first = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(email, "First User", "StrongPass123!"));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        // Duplicate email (different casing) -> 409 Conflict ProblemDetails
        var duplicate = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(email.ToUpperInvariant(), "Second User", "StrongPass123!"));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("application/problem+json", duplicate.Content.Headers.ContentType?.MediaType);

        // Wrong password -> 401 Unauthorized
        var wrongPassword = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, "WrongPassword999!"));
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);

        // Unknown email -> same 401 Unauthorized without enumerating account existence
        var unknownEmail = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("nobody@example.com", "StrongPass123!"));
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
    }

    [Fact]
    public async Task ProtectedEndpoints_WithoutToken_Return401Unauthorized()
    {
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/monitors")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/monitors", new CreateMonitorRequest("API", "https://api.example.com", "GET", 60, 10))).StatusCode);
    }

    [Fact]
    public async Task MonitorCrudAndPauseResumeLifecycle_WorksEndToEndAgainstPostgreSql()
    {
        using var client = await CreateAuthenticatedClientAsync("crud");

        // 1. Create -> 201 Created
        var createResponse = await client.PostAsJsonAsync(
            "/api/monitors",
            new CreateMonitorRequest("Payments Health", "https://api.example.com/health", "GET", 60, null));

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<MonitorResponse>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal($"/api/monitors/{created!.Id}", createResponse.Headers.Location?.ToString());
        Assert.Equal("Payments Health", created.Name);
        Assert.Equal("GET", created.HttpMethod);
        Assert.Equal(10, created.TimeoutSeconds); // defaulted to 10s
        Assert.Equal("Pending", created.Status);
        Assert.True(created.IsActive);

        // 2. List with search filter -> 200 OK
        var listResponse = await client.GetAsync("/api/monitors?page=1&pageSize=10&search=payments");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listPayload = await listResponse.Content.ReadFromJsonAsync<PagedResult<MonitorResponse>>(JsonOptions);
        Assert.NotNull(listPayload);
        Assert.Equal(1, listPayload!.TotalCount);
        Assert.Single(listPayload.Items);

        // 3. Get details -> 200 OK
        var detailResponse = await client.GetAsync($"/api/monitors/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detail = await detailResponse.Content.ReadFromJsonAsync<MonitorDetailResponse>(JsonOptions);
        Assert.NotNull(detail);
        Assert.False(detail!.HasOpenIncident);
        Assert.Null(detail.Uptime24hPercent);

        // 4. Update -> 200 OK
        var updateResponse = await client.PutAsJsonAsync(
            $"/api/monitors/{created.Id}",
            new UpdateMonitorRequest("Payments Health V2", "https://api.example.com/v2/health", "HEAD", 120, 15));
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updated = await updateResponse.Content.ReadFromJsonAsync<MonitorResponse>(JsonOptions);
        Assert.Equal("Payments Health V2", updated!.Name);
        Assert.Equal("HEAD", updated.HttpMethod);
        Assert.Equal(120, updated.IntervalSeconds);
        Assert.Equal(15, updated.TimeoutSeconds);

        // 5. Pause -> 200 OK
        var pauseResponse = await client.PostAsync($"/api/monitors/{created.Id}/pause", content: null);
        Assert.Equal(HttpStatusCode.OK, pauseResponse.StatusCode);
        var paused = await pauseResponse.Content.ReadFromJsonAsync<MonitorResponse>(JsonOptions);
        Assert.Equal("Paused", paused!.Status);
        Assert.False(paused.IsActive);

        // 6. Resume -> 200 OK
        var resumeResponse = await client.PostAsync($"/api/monitors/{created.Id}/resume", content: null);
        Assert.Equal(HttpStatusCode.OK, resumeResponse.StatusCode);
        var resumed = await resumeResponse.Content.ReadFromJsonAsync<MonitorResponse>(JsonOptions);
        Assert.Equal("Pending", resumed!.Status);
        Assert.True(resumed.IsActive);

        // 7. Delete -> 204 No Content, subsequent GET -> 404 Not Found
        var deleteResponse = await client.DeleteAsync($"/api/monitors/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        var afterDelete = await client.GetAsync($"/api/monitors/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, afterDelete.StatusCode);
    }

    [Fact]
    public async Task SecurityIsolation_Idor_UserBCannotViewOrModifyUserAMonitor()
    {
        using var userAClient = await CreateAuthenticatedClientAsync("idor-a");
        using var userBClient = await CreateAuthenticatedClientAsync("idor-b");

        // User A creates a private monitor
        var createResponse = await userAClient.PostAsJsonAsync(
            "/api/monitors",
            new CreateMonitorRequest("User A Private API", "https://private-a.example.com/health", "GET", 60, 10));
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var userAMonitor = await createResponse.Content.ReadFromJsonAsync<MonitorResponse>(JsonOptions);
        var monitorId = userAMonitor!.Id;

        // User B list must not include User A's monitor
        var userBList = await userBClient.GetFromJsonAsync<PagedResult<MonitorResponse>>("/api/monitors", JsonOptions);
        Assert.NotNull(userBList);
        Assert.Empty(userBList!.Items);

        // User B attempting GET, PUT, pause, resume, DELETE -> all 404 Not Found (anti-enumeration IDOR protection)
        Assert.Equal(HttpStatusCode.NotFound, (await userBClient.GetAsync($"/api/monitors/{monitorId}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await userBClient.PutAsJsonAsync(
                $"/api/monitors/{monitorId}",
                new UpdateMonitorRequest("Hijacked", "https://evil.example.com", "GET", 60, 10))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await userBClient.PostAsync($"/api/monitors/{monitorId}/pause", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await userBClient.PostAsync($"/api/monitors/{monitorId}/resume", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await userBClient.DeleteAsync($"/api/monitors/{monitorId}")).StatusCode);

        // Verify User A's monitor is completely intact
        var stillIntact = await userAClient.GetFromJsonAsync<MonitorDetailResponse>($"/api/monitors/{monitorId}", JsonOptions);
        Assert.Equal("User A Private API", stillIntact!.Name);
        Assert.True(stillIntact.IsActive);
    }

    [Theory]
    [InlineData("http://localhost:5000/health")]
    [InlineData("http://127.0.0.1/admin")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://192.168.1.1/")]
    [InlineData("http://[::1]/")]
    [InlineData("ftp://example.com/resource")]
    public async Task SecuritySsrf_PostMonitor_RejectsBlockedUrlsWith400ProblemDetails(string blockedUrl)
    {
        using var client = await CreateAuthenticatedClientAsync("ssrf");

        var response = await client.PostAsJsonAsync(
            "/api/monitors",
            new CreateMonitorRequest("SSRF Probe", blockedUrl, "GET", 60, 10));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        Assert.Equal(400, doc.RootElement.GetProperty("status").GetInt32());
        Assert.True(doc.RootElement.GetProperty("errors").TryGetProperty("url", out _));
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(string prefix)
    {
        var client = factory.CreateClient();
        var email = $"{prefix}-{Guid.NewGuid():N}@example.com";

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(email, $"User {prefix}", "StrongPass123!"));

        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }
}
