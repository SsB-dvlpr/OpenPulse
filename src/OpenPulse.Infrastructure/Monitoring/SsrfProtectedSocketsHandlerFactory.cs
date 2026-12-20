using System.Net;
using System.Net.Sockets;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Common.Security;

namespace OpenPulse.Infrastructure.Monitoring;

/// <summary>
/// Constructs a defense-in-depth SocketsHttpHandler enforcing ADR-004:
/// - Resolves DNS once inside ConnectCallback, validates EVERY returned IPv4/IPv6 address,
///   and opens the TCP socket directly to the validated IP (defeating DNS Rebinding).
/// - Disables automatic redirects (AllowAutoRedirect = false).
/// - Disables cookies and enforces bounded connection pooling.
/// </summary>
public static class SsrfProtectedSocketsHandlerFactory
{
    public static SocketsHttpHandler Create(
        IDnsResolver dnsResolver,
        MonitoringClientOptions options)
    {
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
            MaxConnectionsPerServer = Math.Max(1, options.MaxConnectionsPerServer),
            PooledConnectionLifetime = TimeSpan.FromSeconds(Math.Max(15, options.PooledConnectionLifetimeSeconds)),
            ConnectCallback = (context, cancellationToken) =>
                ConnectWithSsrfValidationAsync(context, dnsResolver, options.AllowPrivateNetworkTargets, cancellationToken)
        };
    }

    internal static async ValueTask<Stream> ConnectWithSsrfValidationAsync(
        SocketsHttpConnectionContext context,
        IDnsResolver dnsResolver,
        bool allowPrivateNetworkTargets,
        CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        var port = context.DnsEndPoint.Port;

        if (!allowPrivateNetworkTargets && SsrfUrlPreValidator.IsBlockedPort(port))
        {
            throw new SsrfViolationException(
                $"Connection to '{host}:{port}' was blocked by SSRF security policy (disallowed target port).");
        }

        var resolvedAddresses = await ResolveAndValidateAddressesAsync(
            host,
            dnsResolver,
            allowPrivateNetworkTargets,
            cancellationToken);

        Exception? lastConnectException = null;

        foreach (var address in resolvedAddresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
            {
                NoDelay = true
            };

            try
            {
                await socket.ConnectAsync(address, port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                socket.Dispose();
                lastConnectException = ex;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        throw new HttpRequestException(
            $"Unable to establish TCP connection to '{host}:{port}'.",
            lastConnectException);
    }

    internal static async Task<IPAddress[]> ResolveAndValidateAddressesAsync(
        string host,
        IDnsResolver dnsResolver,
        bool allowPrivateNetworkTargets,
        CancellationToken cancellationToken)
    {
        var normalizedHost = SsrfUrlPreValidator.NormalizeHost(host);
        var addresses = IPAddress.TryParse(normalizedHost, out var literalAddress)
            ? [literalAddress]
            : await dnsResolver.ResolveAsync(normalizedHost, cancellationToken);

        if (addresses.Length == 0)
        {
            throw new HttpRequestException($"DNS resolution for '{host}' returned no IP addresses.");
        }

        if (!allowPrivateNetworkTargets)
        {
            foreach (var address in addresses)
            {
                if (SsrfUrlPreValidator.IsBlockedIpAddress(address))
                {
                    throw new SsrfViolationException(
                        $"Connection to '{host}' was blocked by SSRF security policy (resolved to a non-public IP range).");
                }
            }
        }

        return addresses;
    }
}
