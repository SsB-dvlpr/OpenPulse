using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using OpenPulse.Infrastructure.Configuration;

namespace OpenPulse.Infrastructure.HealthChecks;

/// <summary>
/// Verifies live PostgreSQL connectivity by executing a lightweight SELECT 1 probe.
/// </summary>
public sealed class PostgreSqlHealthCheck(
    IOptions<DatabaseOptions> databaseOptions,
    ILogger<PostgreSqlHealthCheck> logger) : IHealthCheck
{
    private const int HealthCheckTimeoutSeconds = 5;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var connectionString = databaseOptions.Value.ConnectionString;

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return HealthCheckResult.Unhealthy(
                "PostgreSQL connection string is not configured.");
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Timeout = HealthCheckTimeoutSeconds,
                CommandTimeout = HealthCheckTimeoutSeconds
            };

            await using var connection = new NpgsqlConnection(builder.ConnectionString);
            await connection.OpenAsync(cancellationToken);

            await using var command = new NpgsqlCommand("SELECT 1;", connection);
            var result = await command.ExecuteScalarAsync(cancellationToken);

            return Convert.ToInt32(result) == 1
                ? HealthCheckResult.Healthy("PostgreSQL connection succeeded.")
                : HealthCheckResult.Unhealthy("PostgreSQL returned an unexpected probe result.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "PostgreSQL health check failed.");
            return HealthCheckResult.Unhealthy("Unable to connect to PostgreSQL.");
        }
    }
}
