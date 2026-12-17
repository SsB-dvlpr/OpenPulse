using OpenPulse.Application.Common.Security;

namespace OpenPulse.UnitTests.Application;

public sealed class SsrfUrlPreValidatorTests
{
    private readonly SsrfUrlPreValidator _validator = new();

    [Theory]
    [InlineData("https://api.example.com/health")]
    [InlineData("http://status.example.org:8080/ping")]
    [InlineData("https://93.184.216.34/health")]
    [InlineData("https://[2606:2800:220:1:248:1893:25c8:1946]/")]
    public void Validate_AllowsPublicHttpAndHttpsUrls(string url)
    {
        var result = _validator.Validate(url);
        Assert.True(result.IsAllowed, result.Reason);
    }

    [Theory]
    [InlineData("http://localhost:5000/health")]
    [InlineData("http://admin.localhost/")]
    [InlineData("http://postgres/health")]
    [InlineData("http://service.internal/metrics")]
    [InlineData("http://metadata.google.internal/computeMetadata/v1/")]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://127.255.255.254:8080/")]
    [InlineData("http://[::1]/")]
    [InlineData("http://0.0.0.0/")]
    [InlineData("http://10.0.0.5/")]
    [InlineData("http://172.16.0.1/")]
    [InlineData("http://172.31.255.254/")]
    [InlineData("http://192.168.1.1/")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://100.64.0.1/")]
    [InlineData("http://[fc00::1]/")]
    [InlineData("http://[fd12:3456::1]/")]
    [InlineData("http://[fe80::1]/")]
    [InlineData("http://[::ffff:127.0.0.1]/")]
    [InlineData("http://[::ffff:169.254.169.254]/")]
    [InlineData("ftp://example.com/file")]
    [InlineData("file:///etc/passwd")]
    [InlineData("http://user:pass@example.com/")]
    [InlineData("http://example.com:5432/")]
    [InlineData("http://example.com:6379/")]
    public void Validate_BlocksSsrfPayloadsAndDisallowedSchemes(string blockedUrl)
    {
        var result = _validator.Validate(blockedUrl);
        Assert.False(result.IsAllowed);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
    }
}
