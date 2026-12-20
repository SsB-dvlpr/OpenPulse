using OpenPulse.Api.Configuration;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Common.Models;
using OpenPulse.Application.Features.Incidents;
using OpenPulse.Application.Features.Incidents.DTOs;

namespace OpenPulse.Api.Endpoints;

public static class IncidentEndpoints
{
    public static IEndpointRouteBuilder MapIncidentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/incidents", async (
            int? page,
            int? pageSize,
            string? status,
            Guid? monitorId,
            ICurrentUserService currentUserService,
            IIncidentService incidentService,
            CancellationToken cancellationToken) =>
        {
            var userId = currentUserService.GetRequiredUserId();
            var query = new IncidentListQuery(
                Page: page ?? 1,
                PageSize: pageSize ?? 20,
                Status: status,
                MonitorId: monitorId);
            var result = await incidentService.ListAsync(userId, query, cancellationToken);
            return Results.Ok(result);
        })
        .RequireAuthorization()
        .RequireRateLimiting(RateLimitingOptions.ApiGeneralPolicy)
        .WithTags("Incidents")
        .WithName("ListIncidents")
        .WithSummary("List paginated incidents across all monitors owned by the authenticated user")
        .Produces<PagedResult<IncidentResponse>>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        app.MapGet("/api/monitors/{id:guid}/incidents", async (
            Guid id,
            int? page,
            int? pageSize,
            string? status,
            ICurrentUserService currentUserService,
            IIncidentService incidentService,
            CancellationToken cancellationToken) =>
        {
            var userId = currentUserService.GetRequiredUserId();
            var result = await incidentService.ListByMonitorAsync(
                userId,
                id,
                page ?? 1,
                pageSize ?? 20,
                status,
                cancellationToken);
            return Results.Ok(result);
        })
        .RequireAuthorization()
        .RequireRateLimiting(RateLimitingOptions.ApiGeneralPolicy)
        .WithTags("Incidents")
        .WithName("GetMonitorIncidents")
        .WithSummary("List paginated incident history for a specific monitor owned by the authenticated user")
        .Produces<PagedResult<IncidentResponse>>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }
}
