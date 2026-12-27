using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Domain.Entities;
using OpenPulse.Domain.Enums;
using OpenPulse.Infrastructure.Notifications;
using OpenPulse.IntegrationTests.Persistence;

namespace OpenPulse.IntegrationTests.Notifications;

public sealed class ChannelNotificationDispatcherTests(PostgreSqlContainerFixture fixture)
    : IClassFixture<PostgreSqlContainerFixture>
{
    [Fact]
    public async Task SendsOnlyEnabledSupportedOwnerChannelsAndIsolatesFailures()
    {
        var now = DateTimeOffset.UtcNow;
        var owner = User.Create($"{Guid.NewGuid():N}@example.com", "hash", "Owner", now);
        var other = User.Create($"{Guid.NewGuid():N}@example.com", "hash", "Other", now);
        var failing = NotificationChannel.Create(owner.Id, "Failing", NotificationChannelType.Webhook, "{}", now, true);
        var healthy = NotificationChannel.Create(owner.Id, "Healthy", NotificationChannelType.Webhook, "{}", now, true);
        var disabled = NotificationChannel.Create(owner.Id, "Disabled", NotificationChannelType.Webhook, "{}", now);
        var unauthorized = NotificationChannel.Create(other.Id, "Other user", NotificationChannelType.Webhook, "{}", now, true);
        var unsupported = NotificationChannel.Create(owner.Id, "Unsupported", NotificationChannelType.Email, "{}", now, true);

        await using (var seed = fixture.CreateDbContext())
        {
            seed.Users.AddRange(owner, other);
            seed.NotificationChannels.AddRange(failing, healthy, disabled, unauthorized, unsupported);
            await seed.SaveChangesAsync();
        }

        await using var db = fixture.CreateDbContext();
        var sender = new RecordingSender(failing.Id);
        var dispatcher = new ChannelNotificationDispatcher(
            db, [sender], NullLogger<ChannelNotificationDispatcher>.Instance);
        var payload = new IncidentNotificationPayload(
            Guid.NewGuid(), Guid.NewGuid(), owner.Id, "Orders", "https://example.com", 3, null, now, null);

        await dispatcher.NotifyIncidentOpenedAsync(payload);
        await dispatcher.NotifyIncidentResolvedAsync(payload with { ResolvedAt = now.AddMinutes(1) });

        Assert.Equal(4, sender.Attempts.Count);
        Assert.Contains((healthy.Id, IncidentNotificationEvent.Opened), sender.Attempts);
        Assert.Contains((healthy.Id, IncidentNotificationEvent.Resolved), sender.Attempts);
        Assert.Contains((failing.Id, IncidentNotificationEvent.Opened), sender.Attempts);
        Assert.Contains((failing.Id, IncidentNotificationEvent.Resolved), sender.Attempts);
        Assert.DoesNotContain(sender.Attempts, attempt =>
            attempt.Item1 == disabled.Id || attempt.Item1 == unauthorized.Id || attempt.Item1 == unsupported.Id);
    }

    private sealed class RecordingSender(Guid failingId) : INotificationChannelSender
    {
        public NotificationChannelType ChannelType => NotificationChannelType.Webhook;
        public ConcurrentBag<(Guid, IncidentNotificationEvent)> Attempts { get; } = [];

        public Task SendAsync(NotificationChannel channel, IncidentNotificationEvent notificationEvent,
            IncidentNotificationPayload payload, CancellationToken cancellationToken)
        {
            Attempts.Add((channel.Id, notificationEvent));
            return channel.Id == failingId
                ? Task.FromException(new HttpRequestException("simulated failure"))
                : Task.CompletedTask;
        }
    }
}
