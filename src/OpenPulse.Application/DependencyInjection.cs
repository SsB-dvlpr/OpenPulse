using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Common.Security;
using OpenPulse.Application.Features.Auth;
using OpenPulse.Application.Features.Dashboard;
using OpenPulse.Application.Features.Incidents;
using OpenPulse.Application.Features.Monitoring;
using OpenPulse.Application.Features.Monitors;

namespace OpenPulse.Application;

/// <summary>
/// Registers application use-case services, FluentValidation validators, and SSRF input guard.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ISsrfUrlValidator, SsrfUrlPreValidator>();

        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);

        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IMonitorService, MonitorService>();
        services.AddScoped<IIncidentService, IncidentService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IncidentLifecycleCoordinator>();
        services.AddSingleton<IMonitoringCycleRunner, MonitoringCycleRunner>();

        return services;
    }
}
