using OpenPulse.Api.Configuration;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Common.Models;
using OpenPulse.Application.Features.Monitors;
using OpenPulse.Application.Features.Monitors.DTOs;

namespace OpenPulse.Api.Endpoints;

public static class MonitorEndpoints
{
    public static RouteGroupBuilder MapMonitorEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/monitors")
            .WithTags("Monitors")
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitingOptions.ApiGeneralPolicy);

        group.MapPost("/", async (
            CreateMonitorRequest request,
            ICurrentUserService currentUserService,
            IMonitorService monitorService,
            CancellationToken cancellationToken) =>
        {
            var userId = currentUserService.GetRequiredUserId();
            var created = await monitorService.CreateAsync(userId, request, cancellationToken);
            return Results.Created($"/api/monitors/{created.Id}", created);
        })
        .WithName("CreateMonitor")
        .WithSummary("Create a new HTTP/HTTPS monitor for the authenticated user")
        .Produces<MonitorResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/", async (
            int? page,
            int? pageSize,
            string? status,
            bool? isActive,
            string? search,
            ICurrentUserService currentUserService,
            IMonitorService monitorService,
            CancellationToken cancellationToken) =>
        {
            var userId = currentUserService.GetRequiredUserId();
            var query = new MonitorListQuery(
                Page: page ?? 1,
                PageSize: pageSize ?? 20,
                Status: status,
                IsActive: isActive,
                Search: search);
            var result = await monitorService.ListAsync(userId, query, cancellationToken);
            return Results.Ok(result);
        })
        .WithName("ListMonitors")
        .WithSummary("List monitors owned by the authenticated user with pagination and filtering")
        .Produces<PagedResult<MonitorResponse>>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/{id:guid}", async (
            Guid id,
            ICurrentUserService currentUserService,
            IMonitorService monitorService,
            CancellationToken cancellationToken) =>
        {
            var userId = currentUserService.GetRequiredUserId();
            var monitor = await monitorService.GetByIdAsync(userId, id, cancellationToken);
            return Results.Ok(monitor);
        })
        .WithName("GetMonitorById")
        .WithSummary("Get details and 24-hour stats for a monitor owned by the authenticated user")
        .Produces<MonitorDetailResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{id:guid}", async (
            Guid id,
            UpdateMonitorRequest request,
            ICurrentUserService currentUserService,
            IMonitorService monitorService,
            CancellationToken cancellationToken) =>
        {
            var userId = currentUserService.GetRequiredUserId();
            var updated = await monitorService.UpdateAsync(userId, id, request, cancellationToken);
            return Results.Ok(updated);
        })
        .WithName("UpdateMonitor")
        .WithSummary("Update configuration of a monitor owned by the authenticated user")
        .Produces<MonitorResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/pause", async (
            Guid id,
            ICurrentUserService currentUserService,
            IMonitorService monitorService,
            CancellationToken cancellationToken) =>
        {
            var userId = currentUserService.GetRequiredUserId();
            var paused = await monitorService.PauseAsync(userId, id, cancellationToken);
            return Results.Ok(paused);
        })
        .WithName("PauseMonitor")
        .WithSummary("Pause a monitor (idempotent)")
        .Produces<MonitorResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/resume", async (
            Guid id,
            ICurrentUserService currentUserService,
            IMonitorService monitorService,
            CancellationToken cancellationToken) =>
        {
            var userId = currentUserService.GetRequiredUserId();
            var resumed = await monitorService.ResumeAsync(userId, id, cancellationToken);
            return Results.Ok(resumed);
        })
        .WithName("ResumeMonitor")
        .WithSummary("Resume a paused monitor (idempotent)")
        .Produces<MonitorResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{id:guid}", async (
            Guid id,
            ICurrentUserService currentUserService,
            IMonitorService monitorService,
            CancellationToken cancellationToken) =>
        {
            var userId = currentUserService.GetRequiredUserId();
            await monitorService.DeleteAsync(userId, id, cancellationToken);
            return Results.NoContent();
        })
        .WithName("DeleteMonitor")
        .WithSummary("Delete a monitor and cascade-delete its checks and incidents")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{id:guid}/checks", async (
            Guid id,
            int? page,
            int? pageSize,
            DateTimeOffset? from,
            DateTimeOffset? to,
            bool? isUp,
            ICurrentUserService currentUserService,
            IMonitorService monitorService,
            CancellationToken cancellationToken) =>
        {
            var userId = currentUserService.GetRequiredUserId();
            var query = new MonitorCheckHistoryQuery(
                Page: page ?? 1,
                PageSize: pageSize ?? 20,
                From: from,
                To: to,
                IsUp: isUp);
            var checks = await monitorService.GetChecksAsync(userId, id, query, cancellationToken);
            return Results.Ok(checks);
        })
        .WithName("GetMonitorChecks")
        .WithSummary("Get paginated check execution history for a monitor owned by the authenticated user")
        .Produces<PagedResult<MonitorCheckResponse>>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

        return group;
    }
}
