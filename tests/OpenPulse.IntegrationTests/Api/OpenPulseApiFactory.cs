using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenPulse.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace OpenPulse.IntegrationTests.Api;

/// <summary>
/// Full-stack API test factory backed by an isolated Testcontainers PostgreSQL 17 instance
/// with EF Core migrations applied automatically on startup.
/// </summary>
public sealed class OpenPulseApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestJwtSigningKey = "OpenPulse_Testcontainers_Api_Jwt_Signing_Key_2026_Secure!";

    private readonly PostgreSqlContainer _postgresContainer = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("openpulse_api_test")
        .WithUsername("openpulse_test")
        .WithPassword("openpulse_test_pw")
        .Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = _postgresContainer.GetConnectionString(),
                ["Jwt:SigningKey"] = TestJwtSigningKey,
                ["Jwt:Issuer"] = "OpenPulse.Api.Tests",
                ["Jwt:Audience"] = "OpenPulse.Client.Tests",
                ["Jwt:AccessTokenExpirationMinutes"] = "15",
                ["Jwt:RefreshTokenExpirationDays"] = "7",
                ["RateLimiting:Enabled"] = "true",
                ["RateLimiting:AuthPermitLimit"] = "1000",
                ["RateLimiting:AuthWindowSeconds"] = "60",
                ["RateLimiting:ApiPermitLimit"] = "5000",
                ["RateLimiting:ApiWindowSeconds"] = "60"
            });
        });
    }

    public async Task InitializeAsync()
    {
        await _postgresContainer.StartAsync();

        using var scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<OpenPulseDbContext>();
        await dbContext.Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgresContainer.DisposeAsync();
    }
}
