using Microsoft.EntityFrameworkCore;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Infrastructure.Persistence;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.Infrastructure.Monitoring;

/// <summary>
/// Atomically claims due active monitors using PostgreSQL FOR UPDATE SKIP LOCKED
/// and sets a temporary lease (`locked_until`) to prevent overlapping checks.
/// </summary>
public sealed class PostgreSqlMonitorLeaseStore(OpenPulseDbContext dbContext) : IMonitorLeaseStore
{
    public async Task<IReadOnlyList<DomainMonitor>> ClaimDueMonitorsAsync(
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        var effectiveBatchSize = Math.Max(1, batchSize);

        var claimed = await dbContext.Monitors
            .FromSqlInterpolated(
                $"""
                WITH due_monitors AS (
                    SELECT id
                    FROM monitors
                    WHERE is_active = TRUE
                      AND next_check_at <= NOW()
                      AND (locked_until IS NULL OR locked_until <= NOW())
                    ORDER BY next_check_at ASC
                    LIMIT {effectiveBatchSize}
                    FOR UPDATE SKIP LOCKED
                )
                UPDATE monitors m
                SET locked_until = NOW() + make_interval(secs => m.timeout_seconds + 30)
                FROM due_monitors d
                WHERE m.id = d.id
                RETURNING m.*
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return claimed;
    }
}
