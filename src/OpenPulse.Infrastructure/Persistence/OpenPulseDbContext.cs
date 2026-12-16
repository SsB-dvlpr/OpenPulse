using Microsoft.EntityFrameworkCore;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Domain.Entities;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.Infrastructure.Persistence;

/// <summary>
/// Primary Entity Framework Core DbContext mapped to PostgreSQL.
/// </summary>
public sealed class OpenPulseDbContext(DbContextOptions<OpenPulseDbContext> options)
    : DbContext(options), IApplicationDbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<DomainMonitor> Monitors => Set<DomainMonitor>();
    public DbSet<MonitorCheck> MonitorChecks => Set<MonitorCheck>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<NotificationChannel> NotificationChannels => Set<NotificationChannel>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OpenPulseDbContext).Assembly);
    }
}
