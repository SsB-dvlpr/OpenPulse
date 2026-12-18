using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Common.Security;
using OpenPulse.Domain.Enums;
using OpenPulse.Infrastructure.Monitoring;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.UnitTests.Monitoring;

public sealed class MonitorCheckExecutorTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ExecuteAsync_WhenTargetReturns200Ok_ReturnsSuccessWithStatusAndLatency()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        var executor = CreateExecutor(handler);
        var monitor = CreateMonitor(HttpMethodType.GET, "https://api.example.com/health", timeoutSeconds: 10);

        var result = await executor.ExecuteAsync(monitor);

        Assert.True(result.IsSuccess);
        Assert.Equal(200, result.StatusCode);
        Assert.True(result.ResponseTimeMs >= 0);
        Assert.Null(result.ErrorMessage);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(HttpMethod.Get, handler.LastMethod);
    }

    [Fact]
    public async Task ExecuteAsync_WithHeadMethodAnd204NoContent_ReturnsSuccess()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent)));

        var executor = CreateExecutor(handler);
        var monitor = CreateMonitor(HttpMethodType.HEAD, "https://api.example.com/ping", timeoutSeconds: 10);

        var result = await executor.ExecuteAsync(monitor);

        Assert.True(result.IsSuccess);
        Assert.Equal(204, result.StatusCode);
        Assert.Equal(HttpMethod.Head, handler.LastMethod);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, 404)]
    [InlineData(HttpStatusCode.InternalServerError, 500)]
    [InlineData(HttpStatusCode.ServiceUnavailable, 503)]
    public async Task ExecuteAsync_WhenTargetReturnsNon2xx_ReturnsFailureWithoutRetrying(
        HttpStatusCode statusCode,
        int expectedCode)
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(statusCode)));

        var executor = CreateExecutor(handler, maxRetries: 1);
        var monitor = CreateMonitor(HttpMethodType.GET, "https://api.example.com/health", timeoutSeconds: 10);

        var result = await executor.ExecuteAsync(monitor);

        Assert.False(result.IsSuccess);
        Assert.Equal(expectedCode, result.StatusCode);
        Assert.Contains(expectedCode.ToString(), result.ErrorMessage);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task ExecuteAsync_WhenTargetReturns302RedirectToInternalIp_DoesNotFollowRedirect()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri("http://169.254.169.254/latest/meta-data/");
            return Task.FromResult(response);
        });

        var executor = CreateExecutor(handler);
        var monitor = CreateMonitor(HttpMethodType.GET, "https://redirect.example.com/", timeoutSeconds: 10);

        var result = await executor.ExecuteAsync(monitor);

        Assert.False(result.IsSuccess);
        Assert.Equal(302, result.StatusCode);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task ExecuteAsync_WhenEndpointExceedsTimeout_CancelsCleanlyAndRecordsTimeout()
    {
        var handler = new StubHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var executor = CreateExecutor(handler, maxRetries: 1);
        var monitor = CreateMonitor(HttpMethodType.GET, "https://slow.example.com/health", timeoutSeconds: 1);

        var result = await executor.ExecuteAsync(monitor);

        Assert.False(result.IsSuccess);
        Assert.Null(result.StatusCode);
        Assert.Contains("timed out", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, handler.CallCount); // Timeouts are never retried.
    }

    [Fact]
    public async Task ExecuteAsync_WhenTransientNetworkErrorRecoversOnRetry_ReturnsSuccess()
    {
        var attempt = 0;
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            attempt++;
            if (attempt == 1)
            {
                throw new HttpRequestException(HttpRequestError.ConnectionError, "Temporary socket reset");
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        var executor = CreateExecutor(handler, maxRetries: 1, retryDelayMs: 5);
        var monitor = CreateMonitor(HttpMethodType.GET, "https://flaky.example.com/health", timeoutSeconds: 10);

        var result = await executor.ExecuteAsync(monitor);

        Assert.True(result.IsSuccess);
        Assert.Equal(200, result.StatusCode);
        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task ExecuteAsync_WhenDnsOrNetworkFailsPersistently_HandlesGracefullyWithoutThrowing()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException(HttpRequestError.NameResolutionError, "No such host is known."));

        var executor = CreateExecutor(handler, maxRetries: 1, retryDelayMs: 5);
        var monitor = CreateMonitor(HttpMethodType.GET, "https://nonexistent.example.invalid/health", timeoutSeconds: 10);

        var result = await executor.ExecuteAsync(monitor);

        Assert.False(result.IsSuccess);
        Assert.Null(result.StatusCode);
        Assert.Contains("DNS", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task ExecuteAsync_WhenConnectCallbackThrowsSsrfViolation_RecordsBlockedWithoutRetrying()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException(
                "Blocked",
                new SsrfViolationException("DNS resolved to 169.254.169.254")));

        var executor = CreateExecutor(handler, maxRetries: 1);
        var monitor = CreateMonitor(HttpMethodType.GET, "https://rebind.example.com/health", timeoutSeconds: 10);

        var result = await executor.ExecuteAsync(monitor);

        Assert.False(result.IsSuccess);
        Assert.Null(result.StatusCode);
        Assert.Contains("SSRF", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public void SocketsHandlerFactory_DisablesAutoRedirectAndCookies()
    {
        using var handler = SsrfProtectedSocketsHandlerFactory.Create(
            new StubDnsResolver([IPAddress.Parse("93.184.216.34")]),
            new MonitoringClientOptions());

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
        Assert.NotNull(handler.ConnectCallback);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("10.0.0.1")]
    [InlineData("172.16.0.1")]
    [InlineData("192.168.1.1")]
    [InlineData("169.254.169.254")]
    [InlineData("fe80::1")]
    [InlineData("fc00::1")]
    [InlineData("::ffff:127.0.0.1")]
    public async Task ConnectCallbackDnsValidation_BlocksPrivateLoopbackAndMetadataAddresses(string resolvedIp)
    {
        var dnsResolver = new StubDnsResolver([IPAddress.Parse("93.184.216.34"), IPAddress.Parse(resolvedIp)]);

        await Assert.ThrowsAsync<SsrfViolationException>(() =>
            SsrfProtectedSocketsHandlerFactory.ResolveAndValidateAddressesAsync(
                "evil-rebind.example.com",
                dnsResolver,
                allowPrivateNetworkTargets: false,
                CancellationToken.None));
    }

    [Fact]
    public async Task ConnectCallbackDnsValidation_AllowsValidPublicIpAddresses()
    {
        var publicIp = IPAddress.Parse("93.184.216.34");
        var dnsResolver = new StubDnsResolver([publicIp]);

        var validated = await SsrfProtectedSocketsHandlerFactory.ResolveAndValidateAddressesAsync(
            "api.example.com",
            dnsResolver,
            allowPrivateNetworkTargets: false,
            CancellationToken.None);

        Assert.Single(validated);
        Assert.Equal(publicIp, validated[0]);
    }

    private static HttpMonitorCheckExecutor CreateExecutor(
        HttpMessageHandler handler,
        int maxRetries = 0,
        int retryDelayMs = 10)
    {
        var httpClient = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };

        var options = Options.Create(new MonitoringClientOptions
        {
            AllowPrivateNetworkTargets = false,
            MaxTransientNetworkRetries = maxRetries,
            TransientRetryDelayMs = retryDelayMs
        });

        return new HttpMonitorCheckExecutor(
            new StubHttpClientFactory(httpClient),
            new SsrfUrlPreValidator(),
            options,
            TimeProvider.System,
            NullLogger<HttpMonitorCheckExecutor>.Instance);
    }

    private static DomainMonitor CreateMonitor(HttpMethodType method, string url, int timeoutSeconds) =>
        DomainMonitor.Create(
            Guid.CreateVersion7(),
            "Test Monitor",
            url,
            method,
            intervalSeconds: 60,
            timeoutSeconds: timeoutSeconds,
            utcNow: FixedNow);

    private sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        public int CallCount { get; private set; }
        public HttpMethod? LastMethod { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            LastMethod = request.Method;
            return responder(request, cancellationToken);
        }
    }

    private sealed class StubDnsResolver(IPAddress[] addresses) : IDnsResolver
    {
        public Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken = default)
            => Task.FromResult(addresses);
    }
}
