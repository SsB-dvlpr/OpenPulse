using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenPulse.Domain.Common;
using OpenPulse.Domain.Entities;

namespace OpenPulse.Infrastructure.Persistence.Configurations;

public sealed class MonitorCheckConfiguration : IEntityTypeConfiguration<MonitorCheck>
{
    public void Configure(EntityTypeBuilder<MonitorCheck> builder)
    {
        builder.ToTable("monitor_checks", table =>
        {
            table.HasCheckConstraint(
                "ck_monitor_checks_status_code",
                $"status_code IS NULL OR (status_code >= {MonitoringConstraints.MinHttpStatusCode} AND status_code <= {MonitoringConstraints.MaxHttpStatusCode})");
            table.HasCheckConstraint(
                "ck_monitor_checks_response_time_ms",
                "response_time_ms >= 0");
        });

        builder.HasKey(check => check.Id)
            .HasName("pk_monitor_checks");

        builder.Property(check => check.Id)
            .HasColumnName("id")
            .HasColumnType("bigint")
            .UseIdentityAlwaysColumn();

        builder.Property(check => check.MonitorId)
            .HasColumnName("monitor_id")
            .HasColumnType("uuid")
            .IsRequired();

        builder.Property(check => check.IsUp)
            .HasColumnName("is_up")
            .HasColumnType("boolean")
            .IsRequired();

        builder.Property(check => check.StatusCode)
            .HasColumnName("status_code")
            .HasColumnType("smallint")
            .IsRequired(false);

        builder.Property(check => check.ResponseTimeMs)
            .HasColumnName("response_time_ms")
            .HasColumnType("integer")
            .IsRequired();

        builder.Property(check => check.ErrorMessage)
            .HasColumnName("error_message")
            .HasColumnType($"varchar({MonitoringConstraints.MaxErrorMessageLength})")
            .HasMaxLength(MonitoringConstraints.MaxErrorMessageLength)
            .IsRequired(false);

        builder.Property(check => check.CheckedAt)
            .HasColumnName("checked_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("NOW()")
            .IsRequired();

        builder.HasOne(check => check.Monitor)
            .WithMany(monitor => monitor.Checks)
            .HasForeignKey(check => check.MonitorId)
            .HasConstraintName("fk_monitor_checks_monitors_monitor_id")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(check => new { check.MonitorId, check.CheckedAt })
            .HasDatabaseName("ix_monitor_checks_monitor_id_checked_at")
            .IsDescending(false, true);

        builder.HasIndex(check => check.CheckedAt)
            .HasDatabaseName("ix_monitor_checks_checked_at");
    }
}
