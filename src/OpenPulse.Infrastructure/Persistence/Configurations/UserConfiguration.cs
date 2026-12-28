using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenPulse.Domain.Common;
using OpenPulse.Domain.Entities;

namespace OpenPulse.Infrastructure.Persistence.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", table =>
        {
            table.HasCheckConstraint(
                "ck_users_display_name_not_empty",
                "char_length(trim(display_name)) > 0");
        });

        builder.HasKey(user => user.Id)
            .HasName("pk_users");

        builder.Property(user => user.Id)
            .HasColumnName("id")
            .HasColumnType("uuid")
            .ValueGeneratedNever();

        builder.Property(user => user.Email)
            .HasColumnName("email")
            .HasColumnType($"varchar({MonitoringConstraints.MaxEmailLength})")
            .HasMaxLength(MonitoringConstraints.MaxEmailLength)
            .IsRequired();

        builder.Property(user => user.PasswordHash)
            .HasColumnName("password_hash")
            .HasColumnType($"varchar({MonitoringConstraints.MaxPasswordHashLength})")
            .HasMaxLength(MonitoringConstraints.MaxPasswordHashLength)
            .IsRequired();

        builder.Property(user => user.DisplayName)
            .HasColumnName("display_name")
            .HasColumnType($"varchar({MonitoringConstraints.MaxDisplayNameLength})")
            .HasMaxLength(MonitoringConstraints.MaxDisplayNameLength)
            .IsRequired();

        builder.Property(user => user.RefreshTokenHash)
            .IsConcurrencyToken()
            .HasColumnName("refresh_token_hash")
            .HasColumnType($"varchar({MonitoringConstraints.MaxRefreshTokenHashLength})")
            .HasMaxLength(MonitoringConstraints.MaxRefreshTokenHashLength)
            .IsRequired(false);

        builder.Property(user => user.RefreshTokenExpiresAt)
            .HasColumnName("refresh_token_expires_at")
            .HasColumnType("timestamptz")
            .IsRequired(false);

        builder.Property(user => user.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("NOW()")
            .IsRequired();

        builder.Property(user => user.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .HasDefaultValueSql("NOW()")
            .IsRequired();

        builder.HasIndex(user => user.Email)
            .HasDatabaseName("ux_users_email")
            .IsUnique();

        builder.Navigation(user => user.Monitors)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Navigation(user => user.NotificationChannels)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
