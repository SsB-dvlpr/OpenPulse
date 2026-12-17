using OpenPulse.Application.Common.Security;
using OpenPulse.Application.Features.Auth.DTOs;
using OpenPulse.Application.Features.Auth.Validators;
using OpenPulse.Application.Features.Monitors.DTOs;
using OpenPulse.Application.Features.Monitors.Validators;

namespace OpenPulse.UnitTests.Application;

public sealed class ValidatorTests
{
    private readonly RegisterRequestValidator _registerValidator = new();
    private readonly LoginRequestValidator _loginValidator = new();
    private readonly CreateMonitorRequestValidator _createMonitorValidator = new(new SsrfUrlPreValidator());
    private readonly UpdateMonitorRequestValidator _updateMonitorValidator = new(new SsrfUrlPreValidator());

    [Fact]
    public void RegisterValidator_AcceptsValidRequest()
    {
        var result = _registerValidator.Validate(
            new RegisterRequest("ada@example.com", "Ada Lovelace", "StrongPass1"));

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("not-an-email", "Ada", "StrongPass1")]
    [InlineData("ada@example.com", "", "StrongPass1")]
    [InlineData("ada@example.com", "Ada", "short1A")]
    [InlineData("ada@example.com", "Ada", "alllowercase1")]
    [InlineData("ada@example.com", "Ada", "ALLUPPERCASE1")]
    [InlineData("ada@example.com", "Ada", "NoDigitsHere")]
    public void RegisterValidator_RejectsInvalidPayloads(string email, string displayName, string password)
    {
        var result = _registerValidator.Validate(new RegisterRequest(email, displayName, password));
        Assert.False(result.IsValid);
    }

    [Fact]
    public void LoginValidator_RejectsEmptyFields()
    {
        var result = _loginValidator.Validate(new LoginRequest("", ""));
        Assert.False(result.IsValid);
    }

    [Theory]
    [InlineData("GET", 60, 10)]
    [InlineData("HEAD", 300, 1)]
    [InlineData("get", 86400, 30)]
    [InlineData("head", 60, null)]
    public void CreateMonitorValidator_AcceptsValidMonitorConfigurations(
        string method,
        int intervalSeconds,
        int? timeoutSeconds)
    {
        var result = _createMonitorValidator.Validate(
            new CreateMonitorRequest("Payments API", "https://api.example.com/health", method, intervalSeconds, timeoutSeconds));

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("", "https://api.example.com/health", "GET", 60, 10)]
    [InlineData("Bad Method", "https://api.example.com/health", "POST", 60, 10)]
    [InlineData("Bad Method", "https://api.example.com/health", "DELETE", 60, 10)]
    [InlineData("Too Fast", "https://api.example.com/health", "GET", 59, 10)]
    [InlineData("Too Slow", "https://api.example.com/health", "GET", 86401, 10)]
    [InlineData("Zero Timeout", "https://api.example.com/health", "GET", 60, 0)]
    [InlineData("High Timeout", "https://api.example.com/health", "GET", 60, 31)]
    [InlineData("SSRF Localhost", "http://localhost:5000/health", "GET", 60, 10)]
    [InlineData("SSRF Loopback", "http://127.0.0.1/admin", "GET", 60, 10)]
    [InlineData("SSRF Metadata", "http://169.254.169.254/latest/meta-data/", "GET", 60, 10)]
    public void CreateAndUpdateMonitorValidators_RejectInvalidOrSsrfPayloads(
        string name,
        string url,
        string method,
        int intervalSeconds,
        int? timeoutSeconds)
    {
        var createResult = _createMonitorValidator.Validate(
            new CreateMonitorRequest(name, url, method, intervalSeconds, timeoutSeconds));
        var updateResult = _updateMonitorValidator.Validate(
            new UpdateMonitorRequest(name, url, method, intervalSeconds, timeoutSeconds));

        Assert.False(createResult.IsValid);
        Assert.False(updateResult.IsValid);
    }
}
