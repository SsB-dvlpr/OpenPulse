using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace OpenPulse.IntegrationTests;

public sealed class ApiHealthSmokeTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private const string TestSigningKey = "OpenPulse_Integration_Test_Signing_Key_At_Least_32_Bytes_Long!";

    [Fact]
    public async Task HealthLiveEndpoint_ReturnsOkWithHealthyJsonStatus()
    {
        using var testFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:SigningKey"] = TestSigningKey
                });
            });
        });

        using var client = testFactory.CreateClient();

        using var response = await client.GetAsync("/health/live");
        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(content);
        Assert.Equal("Healthy", document.RootElement.GetProperty("status").GetString());
        Assert.Equal("OpenPulse.Api", document.RootElement.GetProperty("service").GetString());
    }
}
