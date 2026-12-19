using Microsoft.EntityFrameworkCore;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Features.Dashboard.DTOs;
using OpenPulse.Application.Features.Incidents.DTOs;
using OpenPulse.Domain.Enums;

namespace OpenPulse.Application.Features.Dashboard;

public interface IDashboardService
{
    Task<DashboardSummaryResponse> GetSummaryAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}

public sealed class DashboardService(
    IApplicationDbContext dbContext,
    TimeProvider timeProvider) : IDashboardService
{
    private const int RecentItemsLimit = 10;

    public async Task<DashboardSummaryResponse> GetSummaryAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var monitorStats = await dbContext.Monitors
            .AsNoTracking()
            .Where(m => m.UserId == userId)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Active = g.Count(m => m.IsActive),
                Up = g.Count(m => m.Status == MonitorStatus.Up),
                Down = g.Count(m => m.Status == MonitorStatus.Down),
                Paused = g.Count(m => m.Status == MonitorStatus.Paused),
                Pending = g.Count(m => m.Status == MonitorStatus.Pending)
            })
            .FirstOrDefaultAsync(cancellationToken);

        // Brand-new user empty state: return clean zeros & empty arrays with zero extra queries.
        if (monitorStats is null || monitorStats.Total == 0)
        {
            return new DashboardSummaryResponse(
                TotalMonitors: 0,
                ActiveMonitors: 0,
                UpCount: 0,
                DownCount: 0,
                PausedCount: 0,
                PendingCount: 0,
                ActiveIncidentsCount: 0,
                Uptime24hPercent: null,
                AverageResponseTime24hMs: null,
                RecentChecks: [],
                RecentIncidents: []);
        }

        var since24h = timeProvider.GetUtcNow().AddHours(-24);

        var checkStats24h = await dbContext.MonitorChecks
            .AsNoTracking()
            .Where(c => c.Monitor.UserId == userId && c.CheckedAt >= since24h)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                UpCount = g.Count(c => c.IsUp),
                AvgResponseMs = (double?)g.Average(c => (double)c.ResponseTimeMs)
            })
            .FirstOrDefaultAsync(cancellationToken);

        var uptime24hPercent = DashboardMetricsCalculator.CalculateUptimePercentage(
            checkStats24h?.UpCount ?? 0,
            checkStats24h?.Total ?? 0);

        var avgResponseTime24hMs = DashboardMetricsCalculator.CalculateAverageResponseTimeMs(
            checkStats24h?.AvgResponseMs,
            checkStats24h?.Total ?? 0);

        var activeIncidentsCount = await dbContext.Incidents
            .AsNoTracking()
            .CountAsync(
                i => i.Monitor.UserId == userId && i.Status == IncidentStatus.Open,
                cancellationToken);

        var recentChecks = await dbContext.MonitorChecks
            .AsNoTracking()
            .Where(c => c.Monitor.UserId == userId)
            .OrderByDescending(c => c.CheckedAt)
            .ThenByDescending(c => c.Id)
            .Take(RecentItemsLimit)
            .Select(c => new RecentMonitorCheckResponse(
                c.Id,
                c.MonitorId,
                c.Monitor.Name,
                c.IsUp,
                c.StatusCode.HasValue ? (int)c.StatusCode.Value : null,
                c.ResponseTimeMs,
                c.ErrorMessage,
                c.CheckedAt))
            .ToListAsync(cancellationToken);

        var rawRecentIncidents = await dbContext.Incidents
            .AsNoTracking()
            .Where(i => i.Monitor.UserId == userId)
            .OrderByDescending(i => i.StartedAt)
            .ThenByDescending(i => i.CreatedAt)
            .Take(RecentItemsLimit)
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

        var recentIncidents = rawRecentIncidents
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

        return new DashboardSummaryResponse(
            TotalMonitors: monitorStats.Total,
            ActiveMonitors: monitorStats.Active,
            UpCount: monitorStats.Up,
            DownCount: monitorStats.Down,
            PausedCount: monitorStats.Paused,
            PendingCount: monitorStats.Pending,
            ActiveIncidentsCount: activeIncidentsCount,
            Uptime24hPercent: uptime24hPercent,
            AverageResponseTime24hMs: avgResponseTime24hMs,
            RecentChecks: recentChecks,
            RecentIncidents: recentIncidents);
    }
}
