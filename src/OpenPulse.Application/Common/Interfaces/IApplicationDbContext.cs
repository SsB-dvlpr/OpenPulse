using Microsoft.EntityFrameworkCore;
using OpenPulse.Domain.Entities;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.Application.Common.Interfaces;

/// <summary>
/// Lean persistence abstraction over EF Core DbContext as defined in ADR-002.
/// Avoids unnecessary generic repository wrappers while keeping Application decoupled from Infrastructure.
/// </summary>
public interface IApplicationDbContext
{
    DbSet<User> Users { get; }
    DbSet<DomainMonitor> Monitors { get; }
    DbSet<MonitorCheck> MonitorChecks { get; }
    DbSet<Incident> Incidents { get; }
    DbSet<NotificationChannel> NotificationChannels { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
