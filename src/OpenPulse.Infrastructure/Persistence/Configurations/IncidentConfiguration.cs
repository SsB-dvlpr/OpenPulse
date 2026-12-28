using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenPulse.Domain.Common;
using OpenPulse.Domain.Entities;
using OpenPulse.Domain.Enums;

namespace OpenPulse.Infrastructure.Persistence.Configurations;

public sealed class IncidentConfiguration : IEntityTypeConfiguration<Incident>
{
    public void Configure(EntityTypeBuilder<Incident> builder)
    {
        builder.ToTable("incidents", table =>
        {
            table.HasCheckConstraint(
                "ck_incidents_status",
                "status IN ('Open', 'Resolved')");
            table.HasCheckConstraint(
                "ck_incidents_failure_count",
                $"failure_count >= {MonitoringConstraints.IncidentFailureThreshold}");
            table.HasCheckConstraint(
                "ck_incidents_resolution_consistency",
                "(status = 'Open' AND resolved_at IS NULL) OR (status = 'Resolved' AND resolved_at IS NOT NULL AND resolved_at >= started_at)");
        });

        builder.HasKey(incident => incident.Id)
            .HasName("pk_incidents");

        builder.Property(incident => incident.Id)
            .HasColumnName("id")
            .HasColumnType("uuid")
            .ValueGeneratedNever();

        builder.Property(incident => incident.MonitorId)
            .HasColumnName("monitor_id")
            .HasColumnType("uuid")
            .IsRequired();

        builder.Property(incident => incident.Status)
            .HasColumnName("status")
            .HasColumnType("varchar(20)")
            .HasMaxLength(20)
            .HasConversion<string>()
            .HasDefaultValue(IncidentStatus.Open)
            .HasSentinel(IncidentStatus.Open)
            .IsRequired();

        builder.Property(incident => incident.StartedAt)
            .HasColumnName("started_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(incident => incident.ResolvedAt)
            .HasColumnName("resolved_at")
            .HasColumnType("timestamptz")
            .IsRequired(false);

        builder.Property(incident => incident.FailureCount)
            .HasColumnName("failure_count")
            .HasColumnType("integer")
            .HasDefaultValue(MonitoringConstraints.IncidentFailureThreshold)
            .IsRequired();

        builder.Property(incident => incident.InitialError)
            .HasColumnName("initial_error")
            .HasColumnType($"varchar({MonitoringConstraints.MaxErrorMessageLength})")
            .HasMaxLength(MonitoringConstraints.MaxErrorMessageLength)
            .IsRequired(false);

        builder.Property(incident => incident.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("NOW()")
            .IsRequired();

        builder.Property(incident => incident.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("NOW()")
            .IsRequired();

        builder.HasOne(incident => incident.Monitor)
            .WithMany(monitor => monitor.Incidents)
            .HasForeignKey(incident => incident.MonitorId)
            .HasConstraintName("fk_incidents_monitors_monitor_id")
            .OnDelete(DeleteBehavior.Cascade);

        // Critical invariant: at most one Open incident per monitor at the PostgreSQL level.
        builder.HasIndex(incident => incident.MonitorId)
            .HasDatabaseName("ux_incidents_monitor_open")
            .IsUnique()
            .HasFilter("status = 'Open'");

        builder.HasIndex(incident => new { incident.MonitorId, incident.StartedAt })
            .HasDatabaseName("ix_incidents_monitor_id_started_at")
            .IsDescending(false, true);

        builder.HasIndex(incident => new { incident.Status, incident.StartedAt })
            .HasDatabaseName("ix_incidents_status_started_at")
            .IsDescending(false, true);
    }
}
