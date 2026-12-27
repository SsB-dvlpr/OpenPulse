using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Domain.Entities;
using OpenPulse.Domain.Enums;

namespace OpenPulse.Infrastructure.Notifications;

/// <summary>
/// Sends signed HTTPS incident notifications. Destination and key are operator-provided
/// configuration scoped to the channel ID, never read from user-editable JSON.
/// </summary>
public sealed class WebhookNotificationSender(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ISsrfUrlValidator urlValidator,
    TimeProvider timeProvider) : INotificationChannelSender
{
    public const string HttpClientName = "OpenPulseWebhook";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public NotificationChannelType ChannelType => NotificationChannelType.Webhook;

    public async Task SendAsync(
        NotificationChannel channel,
        IncidentNotificationEvent notificationEvent,
        IncidentNotificationPayload payload,
        CancellationToken cancellationToken)
    {
        if (!channel.IsEnabled || channel.ChannelType != ChannelType || channel.UserId != payload.UserId)
        {
            throw new InvalidOperationException("Notification channel is not eligible for this incident.");
        }

        var destination = configuration.GetSection($"Notifications:WebhookDestinations:{channel.Id:D}");
        var url = destination["Url"];
        var secret = destination["SigningKey"];

        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) || !urlValidator.Validate(url).IsAllowed)
        {
            throw new InvalidOperationException("Webhook destination must be a permitted HTTPS URL without query or fragment.");
        }

        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32)
        {
            throw new InvalidOperationException("Webhook signing key must contain at least 32 UTF-8 bytes.");
        }

        var eventName = notificationEvent switch
        {
            IncidentNotificationEvent.Opened => "incident.opened",
            IncidentNotificationEvent.Resolved => "incident.resolved",
            _ => throw new ArgumentOutOfRangeException(nameof(notificationEvent))
        };
        var eventId = $"{payload.IncidentId:D}:{eventName}";
        var timestamp = timeProvider.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

        // Deliberately omit monitor URL, error strings, user identifiers and credentials.
        var body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            eventId,
            @event = eventName,
            payload.IncidentId,
            payload.MonitorId,
            payload.MonitorName,
            payload.FailureCount,
            payload.StartedAt,
            payload.ResolvedAt
        }, JsonOptions);

        var prefix = Encoding.UTF8.GetBytes(timestamp + ".");
        var signedBytes = new byte[prefix.Length + body.Length];
        prefix.CopyTo(signedBytes, 0);
        body.CopyTo(signedBytes, prefix.Length);
        var digest = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), signedBytes);

        using var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new ByteArrayContent(body)
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add("X-OpenPulse-Event-Id", eventId);
        request.Headers.Add("X-OpenPulse-Timestamp", timestamp);
        request.Headers.Add("X-OpenPulse-Signature", "sha256=" + Convert.ToHexStringLower(digest));

        using var client = httpClientFactory.CreateClient(HttpClientName);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        // Do not read or log arbitrary response bodies; all non-2xx responses (including redirects) fail.
        response.EnsureSuccessStatusCode();
    }
}
