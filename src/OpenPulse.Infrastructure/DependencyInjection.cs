using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Infrastructure.Configuration;
using OpenPulse.Infrastructure.HealthChecks;
using OpenPulse.Infrastructure.Persistence;

namespace OpenPulse.Infrastructure;

/// <summary>
/// Registers infrastructure services, EF Core DbContext, database configuration binding, and health checks.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var resolvedConnectionString = ResolvePostgreSqlConnectionString(configuration);

        services.Configure<DatabaseOptions>(options =>
        {
            options.ConnectionString = resolvedConnectionString;
        });

        services.AddDbContext<OpenPulseDbContext>(options =>
        {
            options.UseNpgsql(
                resolvedConnectionString,
                npgsqlOptions => npgsqlOptions.MigrationsAssembly(typeof(OpenPulseDbContext).Assembly.FullName));
        });

        services.AddScoped<IApplicationDbContext>(serviceProvider =>
            serviceProvider.GetRequiredService<OpenPulseDbContext>());

        services.AddHealthChecks()
            .AddCheck("api", () => HealthCheckResult.Healthy("API process is running."), tags: ["live"])
            .AddCheck<PostgreSqlHealthCheck>("postgresql", failureStatus: HealthStatus.Unhealthy, tags: ["ready"]);

        return services;
    }

    internal static string ResolvePostgreSqlConnectionString(IConfiguration configuration)
    {
        var explicitConnectionString = configuration.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(explicitConnectionString))
        {
            return explicitConnectionString;
        }

        var host = configuration["POSTGRES_HOST"];
        var database = configuration["POSTGRES_DB"];
        var username = configuration["POSTGRES_USER"];
        var password = configuration["POSTGRES_PASSWORD"];

        if (string.IsNullOrWhiteSpace(host) ||
            string.IsNullOrWhiteSpace(database) ||
            string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password))
        {
            return string.Empty;
        }

        var portText = configuration["POSTGRES_PORT"];
        var port = int.TryParse(portText, out var parsedPort) ? parsedPort : 5433;

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = host,
            Port = port,
            Database = database,
            Username = username,
            Password = password
        };

        return builder.ConnectionString;
    }
}
