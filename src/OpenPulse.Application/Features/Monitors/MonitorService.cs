using FluentValidation;
using Microsoft.EntityFrameworkCore;
using OpenPulse.Application.Common.Exceptions;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Common.Models;
using OpenPulse.Application.Features.Monitors.DTOs;
using OpenPulse.Domain.Common;
using OpenPulse.Domain.Enums;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.Application.Features.Monitors;

public interface IMonitorService
{
    Task<MonitorResponse> CreateAsync(Guid userId, CreateMonitorRequest request, CancellationToken cancellationToken = default);
    Task<PagedResult<MonitorResponse>> ListAsync(Guid userId, MonitorListQuery query, CancellationToken cancellationToken = default);
    Task<MonitorDetailResponse> GetByIdAsync(Guid userId, Guid monitorId, CancellationToken cancellationToken = default);
    Task<MonitorResponse> UpdateAsync(Guid userId, Guid monitorId, UpdateMonitorRequest request, CancellationToken cancellationToken = default);
    Task<MonitorResponse> PauseAsync(Guid userId, Guid monitorId, CancellationToken cancellationToken = default);
    Task<MonitorResponse> ResumeAsync(Guid userId, Guid monitorId, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid userId, Guid monitorId, CancellationToken cancellationToken = default);
    Task<PagedResult<MonitorCheckResponse>> GetChecksAsync(Guid userId, Guid monitorId, MonitorCheckHistoryQuery query, CancellationToken cancellationToken = default);
}

public sealed class MonitorService(
    IApplicationDbContext dbContext,
    IValidator<CreateMonitorRequest> createValidator,
    IValidator<UpdateMonitorRequest> updateValidator,
    TimeProvider timeProvider) : IMonitorService
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;

    public async Task<MonitorResponse> CreateAsync(
        Guid userId,
        CreateMonitorRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await createValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            throw AppValidationException.FromFluentFailures(validation.Errors);
        }

        var method = ParseHttpMethod(request.HttpMethod);
        var timeoutSeconds = request.TimeoutSeconds ?? MonitoringConstraints.DefaultTimeoutSeconds;
        var utcNow = timeProvider.GetUtcNow();

        var monitor = DomainMonitor.Create(
            userId,
            request.Name,
            request.Url,
            method,
            request.IntervalSeconds,
            timeoutSeconds,
            utcNow);

        dbContext.Monitors.Add(monitor);
        await dbContext.SaveChangesAsync(cancellationToken);

        return MapResponse(monitor);
    }

    public async Task<PagedResult<MonitorResponse>> ListAsync(
        Guid userId,
        MonitorListQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = query.PageSize <= 0 ? DefaultPageSize : Math.Min(query.PageSize, MaxPageSize);

        // Strict single-user isolation: every query starts scoped to currentUserId.
        var monitorsQuery = dbContext.Monitors
            .AsNoTracking()
            .Where(m => m.UserId == userId);

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            if (!Enum.TryParse<MonitorStatus>(query.Status.Trim(), ignoreCase: true, out var parsedStatus))
            {
                throw new AppValidationException(new Dictionary<string, string[]>
                {
                    ["status"] = ["Status must be one of: Pending, Up, Down, Paused."]
                });
            }

            monitorsQuery = monitorsQuery.Where(m => m.Status == parsedStatus);
        }

        if (query.IsActive.HasValue)
        {
            monitorsQuery = monitorsQuery.Where(m => m.IsActive == query.IsActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            monitorsQuery = monitorsQuery.Where(m =>
                m.Name.ToLower().Contains(term) ||
                m.Url.ToLower().Contains(term));
        }

        var totalCount = await monitorsQuery.CountAsync(cancellationToken);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        var items = await monitorsQuery
            .OrderByDescending(m => m.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(m => new MonitorResponse(
                m.Id,
                m.Name,
                m.Url,
                m.HttpMethod.ToString(),
                m.IntervalSeconds,
                m.TimeoutSeconds,
                m.Status.ToString(),
                m.IsActive,
                m.ConsecutiveFailures,
                m.LastCheckedAt,
                m.NextCheckAt,
                m.CreatedAt,
                m.UpdatedAt))
            .ToListAsync(cancellationToken);

        return new PagedResult<MonitorResponse>(items, page, pageSize, totalCount, totalPages);
    }

    public async Task<MonitorDetailResponse> GetByIdAsync(
        Guid userId,
        Guid monitorId,
        CancellationToken cancellationToken = default)
    {
        var monitor = await dbContext.Monitors
            .AsNoTracking()
            .SingleOrDefaultAsync(m => m.Id == monitorId && m.UserId == userId, cancellationToken)
            ?? throw new NotFoundException($"Monitor '{monitorId}' was not found.");

        var since24h = timeProvider.GetUtcNow().AddHours(-24);

        var stats24h = await dbContext.MonitorChecks
            .AsNoTracking()
            .Where(c => c.MonitorId == monitor.Id && c.CheckedAt >= since24h)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                UpCount = g.Count(c => c.IsUp),
                AvgResponseMs = g.Average(c => (double)c.ResponseTimeMs)
            })
            .FirstOrDefaultAsync(cancellationToken);

        decimal? uptime24hPercent = stats24h is { Total: > 0 }
            ? Math.Round((decimal)stats24h.UpCount * 100m / stats24h.Total, 2)
            : null;

        int? avgResponseTime24hMs = stats24h is { Total: > 0 }
            ? (int)Math.Round(stats24h.AvgResponseMs)
            : null;

        var hasOpenIncident = await dbContext.Incidents
            .AsNoTracking()
            .AnyAsync(i => i.MonitorId == monitor.Id && i.Status == IncidentStatus.Open, cancellationToken);

        return new MonitorDetailResponse(
            monitor.Id,
            monitor.Name,
            monitor.Url,
            monitor.HttpMethod.ToString(),
            monitor.IntervalSeconds,
            monitor.TimeoutSeconds,
            monitor.Status.ToString(),
            monitor.IsActive,
            monitor.ConsecutiveFailures,
            monitor.LastCheckedAt,
            monitor.NextCheckAt,
            uptime24hPercent,
            avgResponseTime24hMs,
            hasOpenIncident,
            monitor.CreatedAt,
            monitor.UpdatedAt);
    }

    public async Task<MonitorResponse> UpdateAsync(
        Guid userId,
        Guid monitorId,
        UpdateMonitorRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await updateValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            throw AppValidationException.FromFluentFailures(validation.Errors);
        }

        var monitor = await dbContext.Monitors
            .SingleOrDefaultAsync(m => m.Id == monitorId && m.UserId == userId, cancellationToken)
            ?? throw new NotFoundException($"Monitor '{monitorId}' was not found.");

        var method = ParseHttpMethod(request.HttpMethod);
        var timeoutSeconds = request.TimeoutSeconds ?? MonitoringConstraints.DefaultTimeoutSeconds;

        monitor.UpdateConfiguration(
            request.Name,
            request.Url,
            method,
            request.IntervalSeconds,
            timeoutSeconds,
            timeProvider.GetUtcNow());

        await dbContext.SaveChangesAsync(cancellationToken);

        return MapResponse(monitor);
    }

    public async Task<MonitorResponse> PauseAsync(
        Guid userId,
        Guid monitorId,
        CancellationToken cancellationToken = default)
    {
        var monitor = await dbContext.Monitors
            .SingleOrDefaultAsync(m => m.Id == monitorId && m.UserId == userId, cancellationToken)
            ?? throw new NotFoundException($"Monitor '{monitorId}' was not found.");

        monitor.Pause(timeProvider.GetUtcNow());
        await dbContext.SaveChangesAsync(cancellationToken);

        return MapResponse(monitor);
    }

    public async Task<MonitorResponse> ResumeAsync(
        Guid userId,
        Guid monitorId,
        CancellationToken cancellationToken = default)
    {
        var monitor = await dbContext.Monitors
            .SingleOrDefaultAsync(m => m.Id == monitorId && m.UserId == userId, cancellationToken)
            ?? throw new NotFoundException($"Monitor '{monitorId}' was not found.");

        monitor.Resume(timeProvider.GetUtcNow());
        await dbContext.SaveChangesAsync(cancellationToken);

        return MapResponse(monitor);
    }

    public async Task DeleteAsync(
        Guid userId,
        Guid monitorId,
        CancellationToken cancellationToken = default)
    {
        var monitor = await dbContext.Monitors
            .SingleOrDefaultAsync(m => m.Id == monitorId && m.UserId == userId, cancellationToken)
            ?? throw new NotFoundException($"Monitor '{monitorId}' was not found.");

        dbContext.Monitors.Remove(monitor);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<PagedResult<MonitorCheckResponse>> GetChecksAsync(
        Guid userId,
        Guid monitorId,
        MonitorCheckHistoryQuery query,
        CancellationToken cancellationToken = default)
    {
        if (query.From.HasValue && query.To.HasValue && query.From.Value > query.To.Value)
        {
            throw new AppValidationException(new Dictionary<string, string[]>
            {
                ["from"] = ["Start timestamp 'from' cannot be later than end timestamp 'to'."]
            });
        }

        // Strict single-user isolation (IDOR prevention): return 404 if monitor does not exist or belongs to another user.
        var monitorOwned = await dbContext.Monitors
            .AsNoTracking()
            .AnyAsync(m => m.Id == monitorId && m.UserId == userId, cancellationToken);

        if (!monitorOwned)
        {
            throw new NotFoundException($"Monitor '{monitorId}' was not found.");
        }

        var page = Math.Max(1, query.Page);
        var pageSize = query.PageSize <= 0 ? DefaultPageSize : Math.Min(query.PageSize, MaxPageSize);

        var checksQuery = dbContext.MonitorChecks
            .AsNoTracking()
            .Where(c => c.MonitorId == monitorId);

        if (query.From.HasValue)
        {
            checksQuery = checksQuery.Where(c => c.CheckedAt >= query.From.Value);
        }

        if (query.To.HasValue)
        {
            checksQuery = checksQuery.Where(c => c.CheckedAt <= query.To.Value);
        }

        if (query.IsUp.HasValue)
        {
            checksQuery = checksQuery.Where(c => c.IsUp == query.IsUp.Value);
        }

        var totalCount = await checksQuery.CountAsync(cancellationToken);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        var items = await checksQuery
            .OrderByDescending(c => c.CheckedAt)
            .ThenByDescending(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new MonitorCheckResponse(
                c.Id,
                c.MonitorId,
                c.IsUp,
                c.StatusCode.HasValue ? (int)c.StatusCode.Value : null,
                c.ResponseTimeMs,
                c.ErrorMessage,
                c.CheckedAt))
            .ToListAsync(cancellationToken);

        return new PagedResult<MonitorCheckResponse>(items, page, pageSize, totalCount, totalPages);
    }

    private static HttpMethodType ParseHttpMethod(string httpMethod) =>
        Enum.Parse<HttpMethodType>(httpMethod.Trim(), ignoreCase: true);

    private static MonitorResponse MapResponse(DomainMonitor monitor) =>
        new(
            monitor.Id,
            monitor.Name,
            monitor.Url,
            monitor.HttpMethod.ToString(),
            monitor.IntervalSeconds,
            monitor.TimeoutSeconds,
            monitor.Status.ToString(),
            monitor.IsActive,
            monitor.ConsecutiveFailures,
            monitor.LastCheckedAt,
            monitor.NextCheckAt,
            monitor.CreatedAt,
            monitor.UpdatedAt);
}
