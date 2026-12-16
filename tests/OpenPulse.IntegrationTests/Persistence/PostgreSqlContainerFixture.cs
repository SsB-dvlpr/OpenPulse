using Microsoft.EntityFrameworkCore;
using OpenPulse.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace OpenPulse.IntegrationTests.Persistence;

/// <summary>
/// Shared Testcontainers PostgreSQL fixture started once per test class
/// and migrated cleanly with EF Core before any persistence test executes.
/// </summary>
public sealed class PostgreSqlContainerFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("openpulse_test")
        .WithUsername("openpulse_test")
        .WithPassword("openpulse_test_pw")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        await using var dbContext = CreateDbContext();
        await dbContext.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _container.DisposeAsync();
    }

    public OpenPulseDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<OpenPulseDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        return new OpenPulseDbContext(options);
    }
}
