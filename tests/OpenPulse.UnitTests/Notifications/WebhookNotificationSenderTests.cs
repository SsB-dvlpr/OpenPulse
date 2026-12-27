using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Common.Security;
using OpenPulse.Domain.Entities;
using OpenPulse.Domain.Enums;
using OpenPulse.Infrastructure.Notifications;

namespace OpenPulse.UnitTests.Notifications;

public sealed class WebhookNotificationSenderTests
{
    private const string SigningKey = "test-signing-key-with-at-least-32-bytes";
    private const string PublicUrl = "https://hooks.example.com/openpulse";
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    [Theory]
    [InlineData(IncidentNotificationEvent.Opened, "incident.opened")]
    [InlineData(IncidentNotificationEvent.Resolved, "incident.resolved")]
    public async Task SendsSignedPostWithMinimalIncidentPayload(IncidentNotificationEvent notificationEvent, string expectedEvent)
    {
        var (channel, payload) = CreateIncident();
        var handler = new RecordingHandler(HttpStatusCode.NoContent);
        var sender = CreateSender(channel, handler);

        await sender.SendAsync(channel, notificationEvent, payload, CancellationToken.None);

        Assert.Equal(WebhookNotificationSender.HttpClientName, handler.ClientName);
        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal(PublicUrl, handler.Url);
        Assert.Equal("application/json", handler.ContentType);
        Assert.Equal($"{payload.IncidentId:D}:{expectedEvent}", handler.EventId);
        Assert.Equal("1800000000", handler.Timestamp);

        var expectedSignature = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(SigningKey),
            Encoding.UTF8.GetBytes(handler.Timestamp + ".").Concat(handler.Body!).ToArray());
        Assert.Equal("sha256=" + Convert.ToHexStringLower(expectedSignature), handler.Signature);

        using var json = JsonDocument.Parse(handler.Body!);
        Assert.Equal(expectedEvent, json.RootElement.GetProperty("event").GetString());
        Assert.Equal(payload.IncidentId, json.RootElement.GetProperty("incidentId").GetGuid());
        Assert.Equal(payload.MonitorName, json.RootElement.GetProperty("monitorName").GetString());
        Assert.False(json.RootElement.TryGetProperty("userId", out _));
        Assert.False(json.RootElement.TryGetProperty("monitorUrl", out _));
        Assert.False(json.RootElement.TryGetProperty("initialError", out _));
    }

    [Theory]
    [InlineData("http://hooks.example.com/webhook")]
    [InlineData("https://localhost/webhook")]
    [InlineData("https://127.0.0.1/webhook")]
    [InlineData("https://169.254.169.254/webhook")]
    [InlineData("https://user:pass@hooks.example.com/webhook")]
    [InlineData("https://hooks.example.com:5432/webhook")]
    [InlineData("https://hooks.example.com/webhook?token=secret")]
    [InlineData("https://hooks.example.com/webhook#fragment")]
    public async Task RejectsUnsafeDestinationsWithoutMakingRequest(string destination)
    {
        var (channel, payload) = CreateIncident();
        var handler = new RecordingHandler(HttpStatusCode.OK);
        var sender = CreateSender(channel, handler, destination);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sender.SendAsync(channel, IncidentNotificationEvent.Opened, payload, CancellationToken.None));
        Assert.Equal(0, handler.RequestCount);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    public async Task RejectsMissingOrWeakSigningKey(string? key)
    {
        var (channel, payload) = CreateIncident();
        var handler = new RecordingHandler(HttpStatusCode.OK);
        var sender = CreateSender(channel, handler, key: key);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sender.SendAsync(channel, IncidentNotificationEvent.Opened, payload, CancellationToken.None));
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task RejectsAnotherUsersChannelAndDisabledChannel()
    {
        var (channel, payload) = CreateIncident();
        var handler = new RecordingHandler(HttpStatusCode.OK);
        var sender = CreateSender(channel, handler);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sender.SendAsync(channel, IncidentNotificationEvent.Opened, payload with { UserId = Guid.NewGuid() }, CancellationToken.None));

        channel.Disable(Now);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sender.SendAsync(channel, IncidentNotificationEvent.Opened, payload, CancellationToken.None));
        Assert.Equal(0, handler.RequestCount);
    }

    [Theory]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task RejectsNonSuccessfulResponses(HttpStatusCode status)
    {
        var (channel, payload) = CreateIncident();
        var handler = new RecordingHandler(status);
        var sender = CreateSender(channel, handler);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            sender.SendAsync(channel, IncidentNotificationEvent.Opened, payload, CancellationToken.None));

        Assert.Equal(1, handler.RequestCount);
    }

    private static (NotificationChannel, IncidentNotificationPayload) CreateIncident()
    {
        var userId = Guid.NewGuid();
        var channel = NotificationChannel.Create(
            userId, "Webhook", NotificationChannelType.Webhook, "{}", Now, isEnabled: true);
        var payload = new IncidentNotificationPayload(
            Guid.NewGuid(), Guid.NewGuid(), userId, "Orders API",
            "https://example.com/health?token=private", 3, "private diagnostic", Now, null);
        return (channel, payload);
    }

    private static WebhookNotificationSender CreateSender(
        NotificationChannel channel,
        RecordingHandler handler,
        string url = PublicUrl,
        string? key = SigningKey)
    {
        var prefix = $"Notifications:WebhookDestinations:{channel.Id:D}";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                [$"{prefix}:Url"] = url,
                [$"{prefix}:SigningKey"] = key
            }).Build();
        return new WebhookNotificationSender(handler, configuration, new SsrfUrlPreValidator(), new FixedTimeProvider());
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class RecordingHandler(HttpStatusCode responseStatus) : HttpMessageHandler, IHttpClientFactory
    {
        public string? ClientName { get; private set; }
        public HttpMethod? Method { get; private set; }
        public string? Url { get; private set; }
        public string? ContentType { get; private set; }
        public string? EventId { get; private set; }
        public string? Timestamp { get; private set; }
        public string? Signature { get; private set; }
        public byte[]? Body { get; private set; }
        public int RequestCount { get; private set; }

        public HttpClient CreateClient(string name)
        {
            ClientName = name;
            return new HttpClient(this, disposeHandler: false);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            Method = request.Method;
            Url = request.RequestUri!.AbsoluteUri;
            ContentType = request.Content!.Headers.ContentType!.MediaType;
            EventId = request.Headers.GetValues("X-OpenPulse-Event-Id").Single();
            Timestamp = request.Headers.GetValues("X-OpenPulse-Timestamp").Single();
            Signature = request.Headers.GetValues("X-OpenPulse-Signature").Single();
            Body = await request.Content.ReadAsByteArrayAsync(cancellationToken);
            return new HttpResponseMessage(responseStatus);
        }
    }
}
