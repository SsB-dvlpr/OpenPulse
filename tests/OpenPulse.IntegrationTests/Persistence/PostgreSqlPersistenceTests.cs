using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenPulse.Domain.Entities;
using OpenPulse.Domain.Enums;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.IntegrationTests.Persistence;

public sealed class PostgreSqlPersistenceTests(PostgreSqlContainerFixture fixture)
    : IClassFixture<PostgreSqlContainerFixture>
{
    [Fact]
    public async Task Migrations_CreateAllExpectedTablesOnFreshPostgreSqlDatabase()
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();

        await using var command = new NpgsqlCommand(
            """
            SELECT table_name
            FROM information_schema.tables
            WHERE table_schema = 'public'
            ORDER BY table_name;
            """,
            connection);

        var tables = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tables.Add(reader.GetString(0));
        }

        Assert.Contains("users", tables);
        Assert.Contains("monitors", tables);
        Assert.Contains("monitor_checks", tables);
        Assert.Contains("incidents", tables);
        Assert.Contains("notification_channels", tables);
    }

    [Fact]
    public async Task AllFiveEntities_PersistAndQueryEndToEnd()
    {
        var now = new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero);

        var user = User.Create("developer@example.com", "pbkdf2_hash_value", "Ada Lovelace", now);
        var monitor = DomainMonitor.Create(
            user.Id,
            "Billing API",
            "https://billing.example.com/health",
            HttpMethodType.HEAD,
            60,
            10,
            now);
        var channel = NotificationChannel.Create(
            user.Id,
            "Primary Webhook",
            NotificationChannelType.Webhook,
            """{"endpoint":"https://hooks.example.com/alerts"}""",
            now);

        monitor.RecordCheckResult(503, 100, "HTTP 503", now.AddMinutes(1));
        monitor.RecordCheckResult(503, 120, "HTTP 503", now.AddMinutes(2));
        var opened = monitor.RecordCheckResult(503, 150, "HTTP 503", now.AddMinutes(3));
        var resolved = monitor.RecordCheckResult(200, 42, null, now.AddMinutes(4));

        await using (var writeContext = fixture.CreateDbContext())
        {
            writeContext.Users.Add(user);
            writeContext.Monitors.Add(monitor);
            writeContext.NotificationChannels.Add(channel);
            await writeContext.SaveChangesAsync();
        }

        await using (var readContext = fixture.CreateDbContext())
        {
            var persistedUser = await readContext.Users
                .AsNoTracking()
                .Include(u => u.Monitors)
                    .ThenInclude(m => m.Checks)
                .Include(u => u.Monitors)
                    .ThenInclude(m => m.Incidents)
                .Include(u => u.NotificationChannels)
                .SingleAsync(u => u.Id == user.Id);

            Assert.Equal("developer@example.com", persistedUser.Email);
            Assert.Single(persistedUser.Monitors);
            Assert.Single(persistedUser.NotificationChannels);

            var persistedMonitor = persistedUser.Monitors.Single();
            Assert.Equal(HttpMethodType.HEAD, persistedMonitor.HttpMethod);
            Assert.Equal(MonitorStatus.Up, persistedMonitor.Status);
            Assert.Equal(0, persistedMonitor.ConsecutiveFailures);
            Assert.Equal(4, persistedMonitor.Checks.Count);
            Assert.All(persistedMonitor.Checks, check => Assert.True(check.Id > 0));

            var persistedIncident = Assert.Single(persistedMonitor.Incidents);
            Assert.Equal(opened.OpenedIncident!.Id, persistedIncident.Id);
            Assert.Equal(IncidentStatus.Resolved, persistedIncident.Status);
            Assert.Equal(resolved.ResolvedIncident!.ResolvedAt, persistedIncident.ResolvedAt);
            Assert.Equal(3, persistedIncident.FailureCount);

            var persistedChannel = persistedUser.NotificationChannels.Single();
            Assert.Equal(NotificationChannelType.Webhook, persistedChannel.ChannelType);
            Assert.False(persistedChannel.IsEnabled);
        }
    }

    [Fact]
    public async Task UniqueIndex_RejectsDuplicateUserEmail()
    {
        var now = DateTimeOffset.UtcNow;
        var first = User.Create("duplicate@example.com", "hash1", "First User", now);
        var second = User.Create("DUPLICATE@example.com", "hash2", "Second User", now);

        await using var dbContext = fixture.CreateDbContext();
        dbContext.Users.Add(first);
        await dbContext.SaveChangesAsync();

        dbContext.Users.Add(second);
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
        var pgException = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, pgException.SqlState);
    }

    [Fact]
    public async Task PartialUniqueIndex_AllowsOnlyOneOpenIncidentPerMonitor_AtATime()
    {
        var now = new DateTimeOffset(2026, 12, 16, 16, 0, 0, TimeSpan.Zero);
        var user = User.Create("incident-test@example.com", "hash", "Ops User", now);
        var monitor = DomainMonitor.Create(
            user.Id,
            "Inventory API",
            "https://inventory.example.com/health",
            HttpMethodType.GET,
            60,
            10,
            now);

        var firstIncident = Incident.Open(monitor.Id, now, 3, "HTTP 500");
        var duplicateOpenIncident = Incident.Open(monitor.Id, now.AddMinutes(1), 3, "HTTP 503");

        await using (var dbContext = fixture.CreateDbContext())
        {
            dbContext.Users.Add(user);
            dbContext.Monitors.Add(monitor);
            dbContext.Incidents.Add(firstIncident);
            await dbContext.SaveChangesAsync();
        }

        await using (var duplicateContext = fixture.CreateDbContext())
        {
            duplicateContext.Incidents.Add(duplicateOpenIncident);
            var exception = await Assert.ThrowsAsync<DbUpdateException>(() => duplicateContext.SaveChangesAsync());
            var pgException = Assert.IsType<PostgresException>(exception.InnerException);
            Assert.Equal(PostgresErrorCodes.UniqueViolation, pgException.SqlState);
        }

        // Once the first incident is resolved, a new Open incident for the same monitor must succeed.
        await using (var resolveContext = fixture.CreateDbContext())
        {
            var trackedFirst = await resolveContext.Incidents.SingleAsync(i => i.Id == firstIncident.Id);
            trackedFirst.Resolve(now.AddMinutes(2));
            await resolveContext.SaveChangesAsync();

            var secondOutageIncident = Incident.Open(monitor.Id, now.AddMinutes(5), 3, "Timeout");
            resolveContext.Incidents.Add(secondOutageIncident);
            await resolveContext.SaveChangesAsync();

            var totalIncidents = await resolveContext.Incidents.CountAsync(i => i.MonitorId == monitor.Id);
            Assert.Equal(2, totalIncidents);
        }
    }

    [Fact]
    public async Task ForeignKeyAndCascadeDelete_EnforceReferentialIntegrity()
    {
        var now = new DateTimeOffset(2026, 12, 16, 17, 0, 0, TimeSpan.Zero);

        // 1. Nonexistent UserId violates FK constraint.
        await using (var invalidFkContext = fixture.CreateDbContext())
        {
            var orphanMonitor = DomainMonitor.Create(
                Guid.CreateVersion7(),
                "Orphan",
                "https://orphan.example.com/health",
                HttpMethodType.GET,
                60,
                10,
                now);
            invalidFkContext.Monitors.Add(orphanMonitor);

            var exception = await Assert.ThrowsAsync<DbUpdateException>(() => invalidFkContext.SaveChangesAsync());
            var pgException = Assert.IsType<PostgresException>(exception.InnerException);
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, pgException.SqlState);
        }

        // 2. Deleting a User cascades deletion to Monitors, Checks, Incidents, and NotificationChannels.
        var user = User.Create("cascade@example.com", "hash", "Cascade User", now);
        var monitor = DomainMonitor.Create(
            user.Id,
            "Cascade API",
            "https://cascade.example.com/health",
            HttpMethodType.GET,
            60,
            10,
            now);
        monitor.RecordCheckResult(500, 100, "HTTP 500", now.AddMinutes(1));
        monitor.RecordCheckResult(500, 100, "HTTP 500", now.AddMinutes(2));
        monitor.RecordCheckResult(500, 100, "HTTP 500", now.AddMinutes(3));
        var channel = NotificationChannel.Create(user.Id, "Email Alert", NotificationChannelType.Email, "{}", now);

        await using (var setupContext = fixture.CreateDbContext())
        {
            setupContext.Users.Add(user);
            setupContext.Monitors.Add(monitor);
            setupContext.NotificationChannels.Add(channel);
            await setupContext.SaveChangesAsync();
        }

        await using (var deleteContext = fixture.CreateDbContext())
        {
            var trackedUser = await deleteContext.Users.SingleAsync(u => u.Id == user.Id);
            deleteContext.Users.Remove(trackedUser);
            await deleteContext.SaveChangesAsync();

            Assert.Equal(0, await deleteContext.Monitors.CountAsync(m => m.UserId == user.Id));
            Assert.Equal(0, await deleteContext.MonitorChecks.CountAsync(c => c.MonitorId == monitor.Id));
            Assert.Equal(0, await deleteContext.Incidents.CountAsync(i => i.MonitorId == monitor.Id));
            Assert.Equal(0, await deleteContext.NotificationChannels.CountAsync(n => n.UserId == user.Id));
        }
    }

    [Fact]
    public async Task CheckConstraints_RejectInvalidIntervalAndHttpMethodAtDatabaseLevel()
    {
        var now = new DateTimeOffset(2026, 12, 16, 18, 0, 0, TimeSpan.Zero);
        var user = User.Create("constraints@example.com", "hash", "Constraint User", now);

        await using var dbContext = fixture.CreateDbContext();
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        var invalidIntervalEx = await Assert.ThrowsAsync<PostgresException>(() =>
            dbContext.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO monitors (id, user_id, name, url, http_method, interval_seconds, timeout_seconds, status, is_active, consecutive_failures, next_check_at)
                VALUES ({Guid.CreateVersion7()}, {user.Id}, 'Too Fast', 'https://example.com', 'GET', 30, 10, 'Pending', TRUE, 0, NOW());
                """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, invalidIntervalEx.SqlState);

        var invalidMethodEx = await Assert.ThrowsAsync<PostgresException>(() =>
            dbContext.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO monitors (id, user_id, name, url, http_method, interval_seconds, timeout_seconds, status, is_active, consecutive_failures, next_check_at)
                VALUES ({Guid.CreateVersion7()}, {user.Id}, 'Unsupported Method', 'https://example.com', 'POST', 60, 10, 'Pending', TRUE, 0, NOW());
                """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, invalidMethodEx.SqlState);
    }
}
