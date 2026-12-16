using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenPulse.Domain.Common;
using OpenPulse.Domain.Entities;

namespace OpenPulse.Infrastructure.Persistence.Configurations;

public sealed class NotificationChannelConfiguration : IEntityTypeConfiguration<NotificationChannel>
{
    public void Configure(EntityTypeBuilder<NotificationChannel> builder)
    {
        builder.ToTable("notification_channels", table =>
        {
            table.HasCheckConstraint(
                "ck_notification_channels_name_not_empty",
                "char_length(trim(name)) > 0");
            table.HasCheckConstraint(
                "ck_notification_channels_channel_type",
                "channel_type IN ('Email', 'Webhook', 'Discord', 'Telegram')");
        });

        builder.HasKey(channel => channel.Id)
            .HasName("pk_notification_channels");

        builder.Property(channel => channel.Id)
            .HasColumnName("id")
            .HasColumnType("uuid")
            .ValueGeneratedNever();

        builder.Property(channel => channel.UserId)
            .HasColumnName("user_id")
            .HasColumnType("uuid")
            .IsRequired();

        builder.Property(channel => channel.Name)
            .HasColumnName("name")
            .HasColumnType($"varchar({MonitoringConstraints.MaxChannelNameLength})")
            .HasMaxLength(MonitoringConstraints.MaxChannelNameLength)
            .IsRequired();

        builder.Property(channel => channel.ChannelType)
            .HasColumnName("channel_type")
            .HasColumnType("varchar(30)")
            .HasMaxLength(30)
            .HasConversion<string>()
            .IsRequired();

        builder.Property(channel => channel.ConfigurationJson)
            .HasColumnName("configuration_json")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'{}'::jsonb")
            .IsRequired();

        builder.Property(channel => channel.IsEnabled)
            .HasColumnName("is_enabled")
            .HasColumnType("boolean")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(channel => channel.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("NOW()")
            .IsRequired();

        builder.Property(channel => channel.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("NOW()")
            .IsRequired();

        builder.HasOne(channel => channel.User)
            .WithMany(user => user.NotificationChannels)
            .HasForeignKey(channel => channel.UserId)
            .HasConstraintName("fk_notification_channels_users_user_id")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(channel => channel.UserId)
            .HasDatabaseName("ix_notification_channels_user_id");
    }
}
