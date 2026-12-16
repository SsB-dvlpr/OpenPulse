using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace OpenPulse.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false),
                    password_hash = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false),
                    display_name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    refresh_token_hash = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: true),
                    refresh_token_expires_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false, defaultValueSql: "NOW()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                    table.CheckConstraint("ck_users_display_name_not_empty", "char_length(trim(display_name)) > 0");
                });

            migrationBuilder.CreateTable(
                name: "monitors",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                    url = table.Column<string>(type: "varchar(2048)", maxLength: 2048, nullable: false),
                    http_method = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false, defaultValue: "GET"),
                    interval_seconds = table.Column<int>(type: "integer", nullable: false, defaultValue: 60),
                    timeout_seconds = table.Column<int>(type: "integer", nullable: false, defaultValue: 10),
                    status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false, defaultValue: "Pending"),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    consecutive_failures = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    last_checked_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    next_check_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false, defaultValueSql: "NOW()"),
                    locked_until = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false, defaultValueSql: "NOW()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_monitors", x => x.id);
                    table.CheckConstraint("ck_monitors_consecutive_failures", "consecutive_failures >= 0");
                    table.CheckConstraint("ck_monitors_http_method", "http_method IN ('GET', 'HEAD')");
                    table.CheckConstraint("ck_monitors_interval_seconds", "interval_seconds >= 60 AND interval_seconds <= 86400");
                    table.CheckConstraint("ck_monitors_name_not_empty", "char_length(trim(name)) > 0");
                    table.CheckConstraint("ck_monitors_status", "status IN ('Pending', 'Up', 'Down', 'Paused')");
                    table.CheckConstraint("ck_monitors_timeout_seconds", "timeout_seconds >= 1 AND timeout_seconds <= 30");
                    table.CheckConstraint("ck_monitors_url_scheme", "url ~ '^https?://'");
                    table.ForeignKey(
                        name: "fk_monitors_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "notification_channels",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    channel_type = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    configuration_json = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false, defaultValueSql: "NOW()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification_channels", x => x.id);
                    table.CheckConstraint("ck_notification_channels_channel_type", "channel_type IN ('Email', 'Webhook', 'Discord', 'Telegram')");
                    table.CheckConstraint("ck_notification_channels_name_not_empty", "char_length(trim(name)) > 0");
                    table.ForeignKey(
                        name: "fk_notification_channels_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "incidents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    monitor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false, defaultValue: "Open"),
                    started_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    failure_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 3),
                    initial_error = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false, defaultValueSql: "NOW()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incidents", x => x.id);
                    table.CheckConstraint("ck_incidents_failure_count", "failure_count >= 3");
                    table.CheckConstraint("ck_incidents_resolution_consistency", "(status = 'Open' AND resolved_at IS NULL) OR (status = 'Resolved' AND resolved_at IS NOT NULL AND resolved_at >= started_at)");
                    table.CheckConstraint("ck_incidents_status", "status IN ('Open', 'Resolved')");
                    table.ForeignKey(
                        name: "fk_incidents_monitors_monitor_id",
                        column: x => x.monitor_id,
                        principalTable: "monitors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "monitor_checks",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    monitor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_up = table.Column<bool>(type: "boolean", nullable: false),
                    status_code = table.Column<short>(type: "smallint", nullable: true),
                    response_time_ms = table.Column<int>(type: "integer", nullable: false),
                    error_message = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    checked_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_monitor_checks", x => x.id);
                    table.CheckConstraint("ck_monitor_checks_response_time_ms", "response_time_ms >= 0");
                    table.CheckConstraint("ck_monitor_checks_status_code", "status_code IS NULL OR (status_code >= 100 AND status_code <= 599)");
                    table.ForeignKey(
                        name: "fk_monitor_checks_monitors_monitor_id",
                        column: x => x.monitor_id,
                        principalTable: "monitors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_incidents_monitor_id_started_at",
                table: "incidents",
                columns: new[] { "monitor_id", "started_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_incidents_status_started_at",
                table: "incidents",
                columns: new[] { "status", "started_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ux_incidents_monitor_open",
                table: "incidents",
                column: "monitor_id",
                unique: true,
                filter: "status = 'Open'");

            migrationBuilder.CreateIndex(
                name: "ix_monitor_checks_checked_at",
                table: "monitor_checks",
                column: "checked_at");

            migrationBuilder.CreateIndex(
                name: "ix_monitor_checks_monitor_id_checked_at",
                table: "monitor_checks",
                columns: new[] { "monitor_id", "checked_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_monitors_due_schedule",
                table: "monitors",
                columns: new[] { "next_check_at", "locked_until" },
                filter: "is_active = TRUE");

            migrationBuilder.CreateIndex(
                name: "ix_monitors_user_id_created_at",
                table: "monitors",
                columns: new[] { "user_id", "created_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_monitors_user_id_status",
                table: "monitors",
                columns: new[] { "user_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_notification_channels_user_id",
                table: "notification_channels",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ux_users_email",
                table: "users",
                column: "email",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "incidents");

            migrationBuilder.DropTable(
                name: "monitor_checks");

            migrationBuilder.DropTable(
                name: "notification_channels");

            migrationBuilder.DropTable(
                name: "monitors");

            migrationBuilder.DropTable(
                name: "users");
        }
    }
}
