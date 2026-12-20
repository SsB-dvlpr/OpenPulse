using System.Net;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Common.Security;
using OpenPulse.Infrastructure.Monitoring;

namespace OpenPulse.UnitTests.Security;

/// <summary>
/// Comprehensive Stage 8 SSRF payload & IPv6/IPv4 bypass regression matrix covering
/// both API URL pre-validation and Worker ConnectCallback DNS/port enforcement.
/// </summary>
public sealed class SsrfSecurityMatrixTests
{
    private readonly SsrfUrlPreValidator _validator = new();

    [Theory]
    // Loopback & unspecified
    [InlineData("http://localhost/")]
    [InlineData("http://localhost:5000/api")]
    [InlineData("http://sub.localhost/admin")]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://127.0.0.2/")]
    [InlineData("http://127.255.255.254/")]
    [InlineData("http://0.0.0.0/")]
    [InlineData("http://0.1.2.3/")]
    [InlineData("http://[::1]/")]
    [InlineData("http://[::]/")]
    // IPv4-mapped IPv6 & IPv6 transition bypass attempts
    [InlineData("http://[::ffff:127.0.0.1]/")]
    [InlineData("http://[::ffff:10.0.0.1]/")]
    [InlineData("http://[::ffff:172.16.0.1]/")]
    [InlineData("http://[::ffff:192.168.1.1]/")]
    [InlineData("http://[::ffff:169.254.169.254]/latest/meta-data/")]
    [InlineData("http://[0:0:0:0:0:ffff:7f00:1]/")]
    [InlineData("http://[::127.0.0.1]/")]
    [InlineData("http://[64:ff9b::127.0.0.1]/")]
    [InlineData("http://[64:ff9b::169.254.169.254]/")]
    [InlineData("http://[2002:7f00:0001::]/")]
    [InlineData("http://[2002:a9fe:a9fe::]/")]
    // RFC 1918 Private, CGNAT, Cloud Metadata, Link-Local, ULA, Multicast, Broadcast
    [InlineData("http://10.0.0.5/")]
    [InlineData("http://172.16.0.1/")]
    [InlineData("http://172.31.255.254/")]
    [InlineData("http://192.168.1.10/")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://100.64.0.1/")]
    [InlineData("http://[fe80::1]/")]
    [InlineData("http://[fc00::1]/")]
    [InlineData("http://[fd00::1]/")]
    [InlineData("http://[ff02::1]/")]
    [InlineData("http://224.0.0.1/")]
    [InlineData("http://255.255.255.255/")]
    // Alternative IP encoding (decimal IPv4 for 127.0.0.1)
    [InlineData("http://2130706433/")]
    // Disallowed schemes
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://example.com/resource")]
    [InlineData("gopher://127.0.0.1:6379/_INFO")]
    [InlineData("dict://127.0.0.1:11211/stat")]
    // Embedded credentials / parser confusion
    [InlineData("http://user:pass@example.com/")]
    [InlineData("https://admin@api.example.com/health")]
    [InlineData("http://@example.com/")]
    [InlineData("http://allowed.example.com@127.0.0.1/")]
    // Blocked internal service ports & internal hostnames
    [InlineData("http://example.com:22/")]
    [InlineData("http://example.com:25/")]
    [InlineData("http://example.com:2375/containers/json")]
    [InlineData("http://example.com:5432/")]
    [InlineData("http://example.com:6379/")]
    [InlineData("http://metadata.google.internal/computeMetadata/v1/")]
    [InlineData("http://postgres:5432/")]
    [InlineData("http://redis.local/")]
    public void PreValidator_BlocksCompleteSsrfPayloadMatrix(string maliciousUrl)
    {
        var result = _validator.Validate(maliciousUrl);

        Assert.False(result.IsAllowed, $"Expected SSRF payload to be blocked: {maliciousUrl}");
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.2")]
    [InlineData("0.0.0.0")]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.0.1")]
    [InlineData("192.168.1.10")]
    [InlineData("100.64.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("224.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:10.0.0.1")]
    [InlineData("::ffff:169.254.169.254")]
    [InlineData("::127.0.0.1")]
    [InlineData("64:ff9b::127.0.0.1")]
    [InlineData("2002:7f00:0001::")]
    [InlineData("fe80::1")]
    [InlineData("fc00::1")]
    [InlineData("fd12:3456:789a::1")]
    [InlineData("ff02::1")]
    public async Task ConnectCallbackGuard_BlocksDnsResolutionToBlockedAndMappedIpv6Ranges(string resolvedIpText)
    {
        var blockedIp = IPAddress.Parse(resolvedIpText);
        // Simulate a dual-record DNS rebinding response containing one public IP + one blocked IP.
        var resolver = new FixedDnsResolver([IPAddress.Parse("93.184.216.34"), blockedIp]);

        await Assert.ThrowsAsync<SsrfViolationException>(() =>
            SsrfProtectedSocketsHandlerFactory.ResolveAndValidateAddressesAsync(
                "rebind-attacker.example.com",
                resolver,
                allowPrivateNetworkTargets: false,
                CancellationToken.None));
    }

    [Theory]
    [InlineData(22)]
    [InlineData(25)]
    [InlineData(2375)]
    [InlineData(3306)]
    [InlineData(5432)]
    [InlineData(6379)]
    [InlineData(11211)]
    [InlineData(27017)]
    public async Task ConnectCallbackGuard_BlocksSensitiveInternalPortsAtSocketLayer(int blockedPort)
    {
        var resolver = new FixedDnsResolver([IPAddress.Parse("93.184.216.34")]);
        using var handler = SsrfProtectedSocketsHandlerFactory.Create(resolver, new MonitoringClientOptions());

        using var client = new HttpClient(handler);
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.GetAsync($"http://public.example.com:{blockedPort}/"));

        Assert.IsType<SsrfViolationException>(ex.InnerException);
    }

    [Theory]
    [InlineData("93.184.216.34")]
    [InlineData("1.1.1.1")]
    [InlineData("8.8.8.8")]
    [InlineData("2606:2800:220:1:248:1893:25c8:1946")]
    public void IsBlockedIpAddress_AllowsLegitimatePublicIps(string publicIp)
    {
        Assert.False(SsrfUrlPreValidator.IsBlockedIpAddress(IPAddress.Parse(publicIp)));
    }

    private sealed class FixedDnsResolver(IPAddress[] addresses) : IDnsResolver
    {
        public Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken = default)
            => Task.FromResult(addresses);
    }
}
