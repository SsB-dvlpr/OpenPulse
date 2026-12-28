using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenPulse.Domain.Common;
using OpenPulse.Domain.Enums;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.Infrastructure.Persistence.Configurations;

public sealed class MonitorConfiguration : IEntityTypeConfiguration<DomainMonitor>
{
    public void Configure(EntityTypeBuilder<DomainMonitor> builder)
    {
        builder.ToTable("monitors", table =>
        {
            table.HasCheckConstraint(
                "ck_monitors_name_not_empty",
                "char_length(trim(name)) > 0");
            table.HasCheckConstraint(
                "ck_monitors_url_scheme",
                "url ~ '^https?://'");
            table.HasCheckConstraint(
                "ck_monitors_http_method",
                "http_method IN ('GET', 'HEAD')");
            table.HasCheckConstraint(
                "ck_monitors_interval_seconds",
                $"interval_seconds >= {MonitoringConstraints.MinIntervalSeconds} AND interval_seconds <= {MonitoringConstraints.MaxIntervalSeconds}");
            table.HasCheckConstraint(
                "ck_monitors_timeout_seconds",
                $"timeout_seconds >= {MonitoringConstraints.MinTimeoutSeconds} AND timeout_seconds <= {MonitoringConstraints.MaxTimeoutSeconds}");
            table.HasCheckConstraint(
                "ck_monitors_status",
                "status IN ('Pending', 'Up', 'Down', 'Paused')");
            table.HasCheckConstraint(
                "ck_monitors_consecutive_failures",
                "consecutive_failures >= 0");
        });

        builder.HasKey(monitor => monitor.Id)
            .HasName("pk_monitors");

        builder.Property(monitor => monitor.Id)
            .HasColumnName("id")
            .HasColumnType("uuid")
            .ValueGeneratedNever();

        builder.Property(monitor => monitor.UserId)
            .HasColumnName("user_id")
            .HasColumnType("uuid")
            .IsRequired();

        builder.Property(monitor => monitor.Name)
            .HasColumnName("name")
            .HasColumnType($"varchar({MonitoringConstraints.MaxMonitorNameLength})")
            .HasMaxLength(MonitoringConstraints.MaxMonitorNameLength)
            .IsRequired();

        builder.Property(monitor => monitor.Url)
            .HasColumnName("url")
            .HasColumnType($"varchar({MonitoringConstraints.MaxUrlLength})")
            .HasMaxLength(MonitoringConstraints.MaxUrlLength)
            .IsRequired();

        builder.Property(monitor => monitor.HttpMethod)
            .HasColumnName("http_method")
            .HasColumnType("varchar(10)")
            .HasMaxLength(10)
            .HasConversion<string>()
            .HasDefaultValue(HttpMethodType.GET)
            .HasSentinel(HttpMethodType.GET)
            .IsRequired();

        builder.Property(monitor => monitor.IntervalSeconds)
            .HasColumnName("interval_seconds")
            .HasColumnType("integer")
            .HasDefaultValue(MonitoringConstraints.DefaultIntervalSeconds)
            .IsRequired();

        builder.Property(monitor => monitor.TimeoutSeconds)
            .HasColumnName("timeout_seconds")
            .HasColumnType("integer")
            .HasDefaultValue(MonitoringConstraints.DefaultTimeoutSeconds)
            .IsRequired();

        builder.Property(monitor => monitor.Status)
            .HasColumnName("status")
            .HasColumnType("varchar(20)")
            .HasMaxLength(20)
            .HasConversion<string>()
            .HasDefaultValue(MonitorStatus.Pending)
            .IsRequired();

        builder.Property(monitor => monitor.IsActive)
            .HasColumnName("is_active")
            .HasColumnType("boolean")
            .HasDefaultValue(true)
            .IsRequired();

        builder.Property(monitor => monitor.ConsecutiveFailures)
            .HasColumnName("consecutive_failures")
            .HasColumnType("integer")
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(monitor => monitor.LastCheckedAt)
            .HasColumnName("last_checked_at")
            .HasColumnType("timestamptz")
            .IsRequired(false);

        builder.Property(monitor => monitor.NextCheckAt)
            .HasColumnName("next_check_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("NOW()")
            .IsRequired();

        builder.Property(monitor => monitor.LockedUntil)
            .IsConcurrencyToken()
            .HasColumnName("locked_until")
            .HasColumnType("timestamptz")
            .IsRequired(false);

        builder.Property(monitor => monitor.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("NOW()")
            .IsRequired();

        builder.Property(monitor => monitor.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("NOW()")
            .IsRequired();

        builder.HasOne(monitor => monitor.User)
            .WithMany(user => user.Monitors)
            .HasForeignKey(monitor => monitor.UserId)
            .HasConstraintName("fk_monitors_users_user_id")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(monitor => new { monitor.UserId, monitor.CreatedAt })
            .HasDatabaseName("ix_monitors_user_id_created_at")
            .IsDescending(false, true);

        builder.HasIndex(monitor => new { monitor.UserId, monitor.Status })
            .HasDatabaseName("ix_monitors_user_id_status");

        builder.HasIndex(monitor => new { monitor.NextCheckAt, monitor.LockedUntil })
            .HasDatabaseName("ix_monitors_due_schedule")
            .HasFilter("is_active = TRUE");

        builder.Navigation(monitor => monitor.Checks)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Navigation(monitor => monitor.Incidents)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
