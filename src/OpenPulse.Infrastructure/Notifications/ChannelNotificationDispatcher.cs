using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Domain.Entities;

namespace OpenPulse.Infrastructure.Notifications;

/// <summary>
/// Delivers committed incident transitions to enabled channels owned by that incident's user.
/// Delivery is best-effort and bounded; a failing channel cannot prevent the others.
/// </summary>
public sealed class ChannelNotificationDispatcher(
    IApplicationDbContext dbContext,
    IEnumerable<INotificationChannelSender> senders,
    ILogger<ChannelNotificationDispatcher> logger) : INotificationDispatcher
{
    private const int MaxChannelsPerIncident = 5;
    private static readonly TimeSpan ChannelTimeout = TimeSpan.FromSeconds(5);

    public Task NotifyIncidentOpenedAsync(
        IncidentNotificationPayload payload, CancellationToken cancellationToken = default) =>
        DispatchAsync(IncidentNotificationEvent.Opened, payload, cancellationToken);

    public Task NotifyIncidentResolvedAsync(
        IncidentNotificationPayload payload, CancellationToken cancellationToken = default) =>
        DispatchAsync(IncidentNotificationEvent.Resolved, payload, cancellationToken);

    private async Task DispatchAsync(
        IncidentNotificationEvent notificationEvent,
        IncidentNotificationPayload payload,
        CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "Incident {Event} notification boundary triggered: IncidentId={IncidentId}, MonitorId={MonitorId}",
            notificationEvent, payload.IncidentId, payload.MonitorId);

        var providers = senders.ToDictionary(sender => sender.ChannelType);
        if (providers.Count == 0)
        {
            return;
        }

        var supportedTypes = providers.Keys.ToArray();
        var channels = await dbContext.NotificationChannels
            .AsNoTracking()
            .Where(channel => channel.UserId == payload.UserId && channel.IsEnabled &&
                              supportedTypes.Contains(channel.ChannelType))
            .OrderBy(channel => channel.CreatedAt)
            .ThenBy(channel => channel.Id)
            .Take(MaxChannelsPerIncident + 1)
            .ToListAsync(cancellationToken);

        if (channels.Count > MaxChannelsPerIncident)
        {
            logger.LogWarning("Notification channel limit reached for incident {IncidentId}.", payload.IncidentId);
        }

        await Task.WhenAll(channels.Take(MaxChannelsPerIncident).Select(channel =>
            SendSafelyAsync(providers[channel.ChannelType], channel, notificationEvent, payload, cancellationToken)));
    }

    private async Task SendSafelyAsync(
        INotificationChannelSender sender,
        NotificationChannel channel,
        IncidentNotificationEvent notificationEvent,
        IncidentNotificationPayload payload,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ChannelTimeout);
        try
        {
            await sender.SendAsync(channel, notificationEvent, payload, timeout.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Do not log exceptions, URLs, request bodies, or credentials from providers.
            logger.LogWarning(
                "Notification delivery failed: IncidentId={IncidentId}, ChannelId={ChannelId}, ErrorType={ErrorType}",
                payload.IncidentId, channel.Id, ex.GetType().Name);
        }
    }
}
