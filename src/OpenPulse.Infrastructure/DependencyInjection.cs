using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Npgsql;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Infrastructure.Authentication;
using OpenPulse.Infrastructure.Configuration;
using OpenPulse.Infrastructure.HealthChecks;
using OpenPulse.Infrastructure.Monitoring;
using OpenPulse.Infrastructure.Notifications;
using OpenPulse.Infrastructure.Persistence;

namespace OpenPulse.Infrastructure;

/// <summary>
/// Registers infrastructure services, EF Core DbContext, authentication services, and health checks.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Configure<IConfiguration>((options, config) =>
            {
                options.ConnectionString = ResolvePostgreSqlConnectionString(config);
            });

        services.AddOptions<JwtOptions>()
            .Configure<IConfiguration>((options, config) =>
            {
                config.GetSection(JwtOptions.SectionName).Bind(options);

                if (string.IsNullOrWhiteSpace(options.SigningKey))
                {
                    options.SigningKey = config["JWT_SIGNING_KEY"] ?? string.Empty;
                }

                if (!string.IsNullOrWhiteSpace(config["JWT_ISSUER"]))
                {
                    options.Issuer = config["JWT_ISSUER"]!;
                }

                if (!string.IsNullOrWhiteSpace(config["JWT_AUDIENCE"]))
                {
                    options.Audience = config["JWT_AUDIENCE"]!;
                }
            });

        services.AddDbContext<OpenPulseDbContext>((serviceProvider, options) =>
        {
            var config = serviceProvider.GetRequiredService<IConfiguration>();
            var connectionString = ResolvePostgreSqlConnectionString(config);
            options.UseNpgsql(
                connectionString,
                npgsqlOptions => npgsqlOptions.MigrationsAssembly(typeof(OpenPulseDbContext).Assembly.FullName));
        });

        services.AddScoped<IApplicationDbContext>(serviceProvider =>
            serviceProvider.GetRequiredService<OpenPulseDbContext>());

        services.AddSingleton<IPasswordHashingService, PasswordHashingService>();
        services.AddSingleton<ITokenService, JwtTokenService>();

        services.AddOptions<MonitoringClientOptions>()
            .Configure<IConfiguration>((options, config) =>
            {
                config.GetSection(MonitoringClientOptions.SectionName).Bind(options);
            });

        services.AddSingleton<IDnsResolver, SystemDnsResolver>();
        services.AddHttpClient(MonitoringClientOptions.HttpClientName, client =>
            {
                // Per-monitor deadlines are strictly enforced via linked CancellationTokenSource in HttpMonitorCheckExecutor.
                client.Timeout = Timeout.InfiniteTimeSpan;
            })
            // Probe URLs can contain private paths or query parameters.
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(serviceProvider =>
            {
                var dnsResolver = serviceProvider.GetRequiredService<IDnsResolver>();
                var monitoringOptions = serviceProvider.GetRequiredService<IOptions<MonitoringClientOptions>>().Value;
                return SsrfProtectedSocketsHandlerFactory.Create(dnsResolver, monitoringOptions);
            });

        services.AddScoped<IMonitorCheckExecutor, HttpMonitorCheckExecutor>();
        services.AddScoped<IMonitorLeaseStore, PostgreSqlMonitorLeaseStore>();
        services.AddHttpClient(WebhookNotificationSender.HttpClientName, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(5);
            })
            // Avoid logging destination paths, which may contain a receiver token.
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(serviceProvider =>
            {
                var handler = SsrfProtectedSocketsHandlerFactory.Create(
                    serviceProvider.GetRequiredService<IDnsResolver>(),
                    new MonitoringClientOptions { AllowPrivateNetworkTargets = false });
                // Proxies must not bypass DNS/IP validation at the destination.
                handler.UseProxy = false;
                return handler;
            });
        services.AddScoped<INotificationChannelSender, WebhookNotificationSender>();
        services.AddScoped<INotificationDispatcher, ChannelNotificationDispatcher>();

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
