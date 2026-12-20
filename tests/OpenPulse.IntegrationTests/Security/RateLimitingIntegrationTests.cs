using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using OpenPulse.Application.Features.Auth.DTOs;
using OpenPulse.IntegrationTests.Api;

namespace OpenPulse.IntegrationTests.Security;

/// <summary>
/// Dedicated Rate Limiting integration test using an isolated WebApplicationFactory override
/// with a strict 3-request auth threshold so all other integration suites remain unaffected.
/// </summary>
public sealed class RateLimitingIntegrationTests(OpenPulseApiFactory baseFactory)
    : IClassFixture<OpenPulseApiFactory>
{
    [Fact]
    public async Task AuthLoginEndpoint_ExceedingConfiguredLimit_Returns429ProblemDetailsWithRetryAfterAndSecurityHeaders()
    {
        using var throttledFactory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:Enabled"] = "true",
                    ["RateLimiting:AuthPermitLimit"] = "3",
                    ["RateLimiting:AuthWindowSeconds"] = "60",
                    ["RateLimiting:ApiPermitLimit"] = "100",
                    ["RateLimiting:ApiWindowSeconds"] = "60"
                });
            });
        });

        using var client = throttledFactory.CreateClient();
        var loginPayload = new LoginRequest("nonexistent-bruteforce@example.com", "WrongPass123!");

        // First 3 requests are permitted by the rate limiter and fail normally with 401 Unauthorized.
        for (var i = 1; i <= 3; i++)
        {
            using var response = await client.PostAsJsonAsync("/api/auth/login", loginPayload);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        // 4th request within the same window must be rejected with 429 Too Many Requests + ProblemDetails + Retry-After.
        using var throttledResponse = await client.PostAsJsonAsync("/api/auth/login", loginPayload);
        Assert.Equal(HttpStatusCode.TooManyRequests, throttledResponse.StatusCode);
        Assert.Equal("application/problem+json", throttledResponse.Content.Headers.ContentType?.MediaType);

        Assert.True(throttledResponse.Headers.TryGetValues("Retry-After", out var retryAfterValues));
        Assert.True(int.TryParse(Assert.Single(retryAfterValues), out var retryAfterSeconds) && retryAfterSeconds >= 1);

        // Security headers must still be present on 429 responses.
        Assert.True(throttledResponse.Headers.Contains("X-Content-Type-Options"));
        Assert.True(throttledResponse.Headers.Contains("X-Frame-Options"));

        var body = await throttledResponse.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        Assert.Equal(429, root.GetProperty("status").GetInt32());
        Assert.Equal("Too many requests.", root.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("traceId").GetString()));
    }
}
