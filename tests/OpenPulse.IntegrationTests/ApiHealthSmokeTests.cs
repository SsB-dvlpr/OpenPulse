using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace OpenPulse.IntegrationTests;

public sealed class ApiHealthSmokeTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task HealthLiveEndpoint_ReturnsOkWithHealthyJsonStatus()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/live");
        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(content);
        Assert.Equal("Healthy", document.RootElement.GetProperty("status").GetString());
        Assert.Equal("OpenPulse.Api", document.RootElement.GetProperty("service").GetString());
    }
}
