using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Npgsql;
using OpenPulse.Infrastructure.Configuration;

namespace OpenPulse.Infrastructure.Persistence;

/// <summary>
/// Design-time factory enabling `dotnet ef` CLI commands (migrations add / database update)
/// to resolve PostgreSQL configuration cleanly from `.env` or environment variables.
/// </summary>
public sealed class OpenPulseDbContextFactory : IDesignTimeDbContextFactory<OpenPulseDbContext>
{
    public OpenPulseDbContext CreateDbContext(string[] args)
    {
        DotEnvLoader.LoadIfPresent();

        var connectionString = ResolveFromEnvironment();
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "PostgreSQL connection string is not configured. Copy .env.example to .env or set ConnectionStrings__DefaultConnection.");
        }

        var optionsBuilder = new DbContextOptionsBuilder<OpenPulseDbContext>();
        optionsBuilder.UseNpgsql(
            connectionString,
            npgsqlOptions => npgsqlOptions.MigrationsAssembly(typeof(OpenPulseDbContext).Assembly.FullName));

        return new OpenPulseDbContext(optionsBuilder.Options);
    }

    private static string ResolveFromEnvironment()
    {
        var explicitConnection = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (!string.IsNullOrWhiteSpace(explicitConnection))
        {
            return explicitConnection;
        }

        var host = Environment.GetEnvironmentVariable("POSTGRES_HOST");
        var database = Environment.GetEnvironmentVariable("POSTGRES_DB");
        var username = Environment.GetEnvironmentVariable("POSTGRES_USER");
        var password = Environment.GetEnvironmentVariable("POSTGRES_PASSWORD");

        if (string.IsNullOrWhiteSpace(host) ||
            string.IsNullOrWhiteSpace(database) ||
            string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password))
        {
            return string.Empty;
        }

        var portText = Environment.GetEnvironmentVariable("POSTGRES_PORT");
        var port = int.TryParse(portText, out var parsedPort) ? parsedPort : 5433;

        return new NpgsqlConnectionStringBuilder
        {
            Host = host,
            Port = port,
            Database = database,
            Username = username,
            Password = password
        }.ConnectionString;
    }
}
