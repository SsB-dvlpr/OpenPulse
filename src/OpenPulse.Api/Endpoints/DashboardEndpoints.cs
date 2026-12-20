using OpenPulse.Api.Configuration;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Features.Dashboard;
using OpenPulse.Application.Features.Dashboard.DTOs;

namespace OpenPulse.Api.Endpoints;

public static class DashboardEndpoints
{
    public static IEndpointRouteBuilder MapDashboardEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dashboard/summary", async (
            ICurrentUserService currentUserService,
            IDashboardService dashboardService,
            CancellationToken cancellationToken) =>
        {
            var userId = currentUserService.GetRequiredUserId();
            var summary = await dashboardService.GetSummaryAsync(userId, cancellationToken);
            return Results.Ok(summary);
        })
        .RequireAuthorization()
        .RequireRateLimiting(RateLimitingOptions.ApiGeneralPolicy)
        .WithTags("Dashboard")
        .WithName("GetDashboardSummary")
        .WithSummary("Get aggregated monitor counts, 24h uptime/latency metrics, recent checks, and recent incidents for the authenticated user")
        .Produces<DashboardSummaryResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        return app;
    }
}
