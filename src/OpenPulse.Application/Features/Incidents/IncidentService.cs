using Microsoft.EntityFrameworkCore;
using OpenPulse.Application.Common.Exceptions;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Common.Models;
using OpenPulse.Application.Features.Incidents.DTOs;
using OpenPulse.Domain.Enums;

namespace OpenPulse.Application.Features.Incidents;

public interface IIncidentService
{
    Task<PagedResult<IncidentResponse>> ListAsync(
        Guid userId,
        IncidentListQuery query,
        CancellationToken cancellationToken = default);

    Task<PagedResult<IncidentResponse>> ListByMonitorAsync(
        Guid userId,
        Guid monitorId,
        int page = 1,
        int pageSize = 20,
        string? status = null,
        CancellationToken cancellationToken = default);
}

public sealed class IncidentService(IApplicationDbContext dbContext) : IIncidentService
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;

    public async Task<PagedResult<IncidentResponse>> ListAsync(
        Guid userId,
        IncidentListQuery query,
        CancellationToken cancellationToken = default)
    {
        var parsedStatus = ParseStatusFilter(query.Status);
        var page = Math.Max(1, query.Page);
        var pageSize = query.PageSize <= 0 ? DefaultPageSize : Math.Min(query.PageSize, MaxPageSize);

        // Strict per-user isolation through monitor ownership.
        var incidentsQuery = dbContext.Incidents
            .AsNoTracking()
            .Where(i => i.Monitor.UserId == userId);

        if (parsedStatus.HasValue)
        {
            incidentsQuery = incidentsQuery.Where(i => i.Status == parsedStatus.Value);
        }

        if (query.MonitorId.HasValue)
        {
            incidentsQuery = incidentsQuery.Where(i => i.MonitorId == query.MonitorId.Value);
        }

        return await ExecutePagedQueryAsync(incidentsQuery, page, pageSize, cancellationToken);
    }

    public async Task<PagedResult<IncidentResponse>> ListByMonitorAsync(
        Guid userId,
        Guid monitorId,
        int page = 1,
        int pageSize = 20,
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        var parsedStatus = ParseStatusFilter(status);

        // Strict IDOR guard: verify monitor exists and belongs to the authenticated user (404 otherwise).
        var isOwned = await dbContext.Monitors
            .AsNoTracking()
            .AnyAsync(m => m.Id == monitorId && m.UserId == userId, cancellationToken);

        if (!isOwned)
        {
            throw new NotFoundException($"Monitor '{monitorId}' was not found.");
        }

        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = pageSize <= 0 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize);

        var incidentsQuery = dbContext.Incidents
            .AsNoTracking()
            .Where(i => i.MonitorId == monitorId && i.Monitor.UserId == userId);

        if (parsedStatus.HasValue)
        {
            incidentsQuery = incidentsQuery.Where(i => i.Status == parsedStatus.Value);
        }

        return await ExecutePagedQueryAsync(incidentsQuery, normalizedPage, normalizedPageSize, cancellationToken);
    }

    private static async Task<PagedResult<IncidentResponse>> ExecutePagedQueryAsync(
        IQueryable<Domain.Entities.Incident> query,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        var rawItems = await query
            .OrderByDescending(i => i.StartedAt)
            .ThenByDescending(i => i.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(i => new
            {
                i.Id,
                i.MonitorId,
                MonitorName = i.Monitor.Name,
                i.Status,
                i.StartedAt,
                i.ResolvedAt,
                i.FailureCount,
                i.InitialError
            })
            .ToListAsync(cancellationToken);

        var items = rawItems
            .Select(i => new IncidentResponse(
                i.Id,
                i.MonitorId,
                i.MonitorName,
                i.Status.ToString(),
                i.StartedAt,
                i.ResolvedAt,
                i.ResolvedAt.HasValue ? (long)Math.Max(0, (i.ResolvedAt.Value - i.StartedAt).TotalSeconds) : null,
                i.FailureCount,
                i.InitialError))
            .ToList();

        return new PagedResult<IncidentResponse>(items, page, pageSize, totalCount, totalPages);
    }

    private static IncidentStatus? ParseStatusFilter(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return null;
        }

        if (!Enum.TryParse<IncidentStatus>(status.Trim(), ignoreCase: true, out var parsed))
        {
            throw new AppValidationException(new Dictionary<string, string[]>
            {
                ["status"] = ["Status must be either 'Open' or 'Resolved'."]
            });
        }

        return parsed;
    }
}
