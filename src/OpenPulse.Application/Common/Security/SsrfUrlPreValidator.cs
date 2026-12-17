using System.Net;
using System.Net.Sockets;
using OpenPulse.Application.Common.Interfaces;

namespace OpenPulse.Application.Common.Security;

/// <summary>
/// Input-level SSRF pre-validation guard rejecting disallowed schemes, embedded credentials,
/// internal hostnames, localhost, loopback, private IPv4/IPv6 ranges, link-local/cloud metadata,
/// and non-public IP literals. Full socket-level DNS rebinding ConnectCallback protection is
/// enforced in the monitoring worker (Stage 5).
/// </summary>
public sealed class SsrfUrlPreValidator : ISsrfUrlValidator
{
    private static readonly HashSet<int> BlockedInternalPorts =
    [
        22,    // SSH
        23,    // Telnet
        25,    // SMTP
        53,    // DNS
        111,   // RPC
        135,   // MSRPC
        139,   // NetBIOS
        445,   // SMB
        1433,  // SQL Server
        2375,  // Docker API (unencrypted)
        2376,  // Docker API (TLS)
        3306,  // MySQL
        3389,  // RDP
        5432,  // PostgreSQL
        5433,  // PostgreSQL (alternate)
        6379,  // Redis
        9200,  // Elasticsearch
        11211, // Memcached
        27017  // MongoDB
    ];

    public SsrfValidationResult Validate(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return SsrfValidationResult.Blocked("Target URL is required.");
        }

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            return SsrfValidationResult.Blocked("Target URL must be a valid absolute HTTP or HTTPS URI.");
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return SsrfValidationResult.Blocked("Only http and https URL schemes are allowed.");
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return SsrfValidationResult.Blocked("Embedded credentials in URLs are not allowed.");
        }

        if (BlockedInternalPorts.Contains(uri.Port))
        {
            return SsrfValidationResult.Blocked($"Target port {uri.Port} is blocked by SSRF security policy.");
        }

        var host = uri.IdnHost.Trim().TrimEnd('.').ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(host))
        {
            return SsrfValidationResult.Blocked("Target URL must contain a valid hostname.");
        }

        // Check if the host is an IP literal (IPv4 or IPv6).
        if (IPAddress.TryParse(host, out var ipAddress))
        {
            return IsBlockedIpAddress(ipAddress)
                ? SsrfValidationResult.Blocked("Target IP address is in a blocked private, loopback, or metadata range.")
                : SsrfValidationResult.Allowed();
        }

        // Block localhost, local/internal TLDs, cloud metadata names, and single-label internal Docker hostnames.
        if (IsBlockedHostname(host))
        {
            return SsrfValidationResult.Blocked("Localhost, internal, and single-label hostnames are blocked by SSRF policy.");
        }

        return SsrfValidationResult.Allowed();
    }

    public static bool IsBlockedHostname(string normalizedHost)
    {
        if (normalizedHost is "localhost" or "ip6-localhost" or "ip6-loopback" or "metadata.google.internal")
        {
            return true;
        }

        if (normalizedHost.EndsWith(".localhost", StringComparison.Ordinal) ||
            normalizedHost.EndsWith(".local", StringComparison.Ordinal) ||
            normalizedHost.EndsWith(".internal", StringComparison.Ordinal) ||
            normalizedHost.EndsWith(".home.arpa", StringComparison.Ordinal))
        {
            return true;
        }

        // Single-label hostnames (e.g., "postgres", "api", "redis") typically resolve to internal Docker/LAN services.
        return !normalizedHost.Contains('.');
    }

    public static bool IsBlockedIpAddress(IPAddress ipAddress)
    {
        if (ipAddress.IsIPv4MappedToIPv6)
        {
            ipAddress = ipAddress.MapToIPv4();
        }

        if (IPAddress.IsLoopback(ipAddress) ||
            ipAddress.Equals(IPAddress.Any) ||
            ipAddress.Equals(IPAddress.IPv6Any) ||
            ipAddress.Equals(IPAddress.Broadcast))
        {
            return true;
        }

        if (ipAddress.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = ipAddress.GetAddressBytes();
            var b0 = bytes[0];
            var b1 = bytes[1];
            var b2 = bytes[2];

            return b0 == 0                                          // 0.0.0.0/8 (unspecified)
                || b0 == 10                                         // 10.0.0.0/8 (RFC 1918 private)
                || b0 == 127                                        // 127.0.0.0/8 (loopback)
                || (b0 == 100 && b1 >= 64 && b1 <= 127)             // 100.64.0.0/10 (CGNAT)
                || (b0 == 169 && b1 == 254)                         // 169.254.0.0/16 (link-local & cloud IMDS)
                || (b0 == 172 && b1 >= 16 && b1 <= 31)              // 172.16.0.0/12 (RFC 1918 private)
                || (b0 == 192 && b1 == 168)                         // 192.168.0.0/16 (RFC 1918 private)
                || (b0 == 192 && b1 == 0 && b2 == 2)                // 192.0.2.0/24 (TEST-NET-1)
                || (b0 == 198 && (b1 == 18 || b1 == 19))            // 198.18.0.0/15 (benchmarking)
                || (b0 == 198 && b1 == 51 && b2 == 100)             // 198.51.100.0/24 (TEST-NET-2)
                || (b0 == 203 && b1 == 0 && b2 == 113)              // 203.0.113.0/24 (TEST-NET-3)
                || b0 >= 224;                                       // 224.0.0.0/4 multicast & 240.0.0.0/4 reserved
        }

        if (ipAddress.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ipAddress.IsIPv6LinkLocal ||
                ipAddress.IsIPv6SiteLocal ||
                ipAddress.IsIPv6Multicast ||
                ipAddress.IsIPv6Teredo)
            {
                return true;
            }

            var bytes = ipAddress.GetAddressBytes();

            // fc00::/7 (Unique Local Address — IPv6 private range)
            if ((bytes[0] & 0xFE) == 0xFC)
            {
                return true;
            }

            // fe80::/10 (Link-local explicit bit check)
            if (bytes[0] == 0xFE && (bytes[1] & 0xC0) == 0x80)
            {
                return true;
            }

            // 2001:db8::/32 (Documentation range)
            if (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0D && bytes[3] == 0xB8)
            {
                return true;
            }
        }

        return false;
    }
}
