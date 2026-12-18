using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Common.Security;
using OpenPulse.Domain.Entities;
using OpenPulse.Domain.Enums;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.Infrastructure.Monitoring;

/// <summary>
/// Executes a single outbound HTTP GET/HEAD probe with strict per-monitor timeout enforcement,
/// Stopwatch latency measurement, ResponseHeadersRead streaming safety, SSRF defense-in-depth,
/// and conservative transient network retry handling.
/// </summary>
public sealed class HttpMonitorCheckExecutor(
    IHttpClientFactory httpClientFactory,
    ISsrfUrlValidator ssrfUrlValidator,
    IOptions<MonitoringClientOptions> optionsAccessor,
    TimeProvider timeProvider,
    ILogger<HttpMonitorCheckExecutor> logger) : IMonitorCheckExecutor
{
    private readonly MonitoringClientOptions _options = optionsAccessor.Value;

    public async Task<MonitorCheckExecutionResult> ExecuteAsync(
        DomainMonitor monitor,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        // Layer 2 pre-flight URL validation before issuing any network call.
        if (!_options.AllowPrivateNetworkTargets)
        {
            var preValidation = ssrfUrlValidator.Validate(monitor.Url);
            if (!preValidation.IsAllowed)
            {
                stopwatch.Stop();
                return new MonitorCheckExecutionResult(
                    IsSuccess: false,
                    StatusCode: null,
                    ResponseTimeMs: (int)stopwatch.ElapsedMilliseconds,
                    ErrorMessage: preValidation.Reason ?? "Blocked by SSRF security policy.",
                    CheckedAt: timeProvider.GetUtcNow());
            }
        }
        else if (!Uri.TryCreate(monitor.Url, UriKind.Absolute, out var parsedUri) ||
                 (parsedUri.Scheme != Uri.UriSchemeHttp && parsedUri.Scheme != Uri.UriSchemeHttps))
        {
            stopwatch.Stop();
            return new MonitorCheckExecutionResult(
                IsSuccess: false,
                StatusCode: null,
                ResponseTimeMs: (int)stopwatch.ElapsedMilliseconds,
                ErrorMessage: "Only http and https URL schemes are allowed.",
                CheckedAt: timeProvider.GetUtcNow());
        }

        var httpMethod = monitor.HttpMethod switch
        {
            HttpMethodType.GET => HttpMethod.Get,
            HttpMethodType.HEAD => HttpMethod.Head,
            _ => throw new InvalidOperationException($"Unsupported HTTP method '{monitor.HttpMethod}'.")
        };

        var client = httpClientFactory.CreateClient(MonitoringClientOptions.HttpClientName);

        // Single linked CancellationTokenSource enforces the strict per-monitor timeout budget
        // across any transient retry attempt while honoring host shutdown cancellation.
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(monitor.TimeoutSeconds));

        var maxAttempts = 1 + Math.Max(0, _options.MaxTransientNetworkRetries);

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(httpMethod, monitor.Url);
                request.Headers.TryAddWithoutValidation("User-Agent", _options.UserAgent);

                // HttpCompletionOption.ResponseHeadersRead avoids buffering arbitrary response bodies into memory.
                using var response = await client.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    timeoutCts.Token);

                stopwatch.Stop();

                var statusCode = (int)response.StatusCode;
                var isUp = MonitorCheck.IsSuccessStatusCode(statusCode);
                var errorMessage = isUp
                    ? null
                    : $"HTTP {statusCode} {response.ReasonPhrase}".Trim();

                return new MonitorCheckExecutionResult(
                    IsSuccess: isUp,
                    StatusCode: statusCode,
                    ResponseTimeMs: (int)stopwatch.ElapsedMilliseconds,
                    ErrorMessage: errorMessage,
                    CheckedAt: timeProvider.GetUtcNow());
            }
            catch (SsrfViolationException ssrfEx)
            {
                stopwatch.Stop();
                logger.LogWarning(
                    "SSRF protection blocked check for Monitor {MonitorId}: {Reason}",
                    monitor.Id,
                    ssrfEx.Message);

                return new MonitorCheckExecutionResult(
                    IsSuccess: false,
                    StatusCode: null,
                    ResponseTimeMs: (int)stopwatch.ElapsedMilliseconds,
                    ErrorMessage: "Blocked by SSRF security policy.",
                    CheckedAt: timeProvider.GetUtcNow());
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Host shutdown requested — propagate cleanly for graceful worker stop.
                throw;
            }
            catch (OperationCanceledException)
            {
                // Per-monitor timeout expired — never retry timeouts to prevent retry storms.
                stopwatch.Stop();
                return new MonitorCheckExecutionResult(
                    IsSuccess: false,
                    StatusCode: null,
                    ResponseTimeMs: (int)stopwatch.ElapsedMilliseconds,
                    ErrorMessage: $"Request timed out after {monitor.TimeoutSeconds} seconds.",
                    CheckedAt: timeProvider.GetUtcNow());
            }
            catch (HttpRequestException httpEx)
            {
                if (httpEx.InnerException is SsrfViolationException)
                {
                    stopwatch.Stop();
                    return new MonitorCheckExecutionResult(
                        IsSuccess: false,
                        StatusCode: null,
                        ResponseTimeMs: (int)stopwatch.ElapsedMilliseconds,
                        ErrorMessage: "Blocked by SSRF security policy.",
                        CheckedAt: timeProvider.GetUtcNow());
                }

                var isTransient = attempt < maxAttempts && IsTransientNetworkFailure(httpEx);
                if (isTransient)
                {
                    logger.LogDebug(
                        "Transient network error on attempt {Attempt}/{MaxAttempts} for Monitor {MonitorId}; retrying shortly.",
                        attempt,
                        maxAttempts,
                        monitor.Id);

                    try
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(0, _options.TransientRetryDelayMs)), timeoutCts.Token);
                        continue;
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        stopwatch.Stop();
                        return new MonitorCheckExecutionResult(
                            IsSuccess: false,
                            StatusCode: null,
                            ResponseTimeMs: (int)stopwatch.ElapsedMilliseconds,
                            ErrorMessage: $"Request timed out after {monitor.TimeoutSeconds} seconds.",
                            CheckedAt: timeProvider.GetUtcNow());
                    }
                }

                stopwatch.Stop();
                return new MonitorCheckExecutionResult(
                    IsSuccess: false,
                    StatusCode: null,
                    ResponseTimeMs: (int)stopwatch.ElapsedMilliseconds,
                    ErrorMessage: FormatNetworkError(httpEx),
                    CheckedAt: timeProvider.GetUtcNow());
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                logger.LogWarning(
                    ex,
                    "Unexpected probe failure for Monitor {MonitorId}.",
                    monitor.Id);

                return new MonitorCheckExecutionResult(
                    IsSuccess: false,
                    StatusCode: null,
                    ResponseTimeMs: (int)stopwatch.ElapsedMilliseconds,
                    ErrorMessage: "Unexpected network error during health check.",
                    CheckedAt: timeProvider.GetUtcNow());
            }
        }

        stopwatch.Stop();
        return new MonitorCheckExecutionResult(
            IsSuccess: false,
            StatusCode: null,
            ResponseTimeMs: (int)stopwatch.ElapsedMilliseconds,
            ErrorMessage: "Health check failed.",
            CheckedAt: timeProvider.GetUtcNow());
    }

    private static bool IsTransientNetworkFailure(HttpRequestException exception)
    {
        return exception.HttpRequestError is
            HttpRequestError.ConnectionError or
            HttpRequestError.NameResolutionError or
            HttpRequestError.ResponseEnded or
            HttpRequestError.Unknown;
    }

    private static string FormatNetworkError(HttpRequestException exception)
    {
        if (exception.InnerException is SocketException socketEx)
        {
            return $"Network error ({socketEx.SocketErrorCode}).";
        }

        return exception.HttpRequestError switch
        {
            HttpRequestError.NameResolutionError => "DNS name resolution failed.",
            HttpRequestError.ConnectionError => "Connection failed.",
            HttpRequestError.SecureConnectionError => "TLS/SSL handshake failed.",
            _ => "HTTP network request failed."
        };
    }
}
