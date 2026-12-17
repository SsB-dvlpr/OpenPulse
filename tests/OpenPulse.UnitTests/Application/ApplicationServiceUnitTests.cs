using Microsoft.EntityFrameworkCore;
using OpenPulse.Application.Common.Exceptions;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Common.Security;
using OpenPulse.Application.Features.Auth;
using OpenPulse.Application.Features.Auth.DTOs;
using OpenPulse.Application.Features.Auth.Validators;
using OpenPulse.Application.Features.Monitors;
using OpenPulse.Application.Features.Monitors.DTOs;
using OpenPulse.Application.Features.Monitors.Validators;
using OpenPulse.Domain.Entities;
using DomainMonitor = OpenPulse.Domain.Entities.Monitor;

namespace OpenPulse.UnitTests.Application;

public sealed class ApplicationServiceUnitTests
{
    [Fact]
    public async Task AuthService_RegisterWithWeakPassword_ThrowsAppValidationExceptionBeforeDbAccess()
    {
        var service = new AuthService(
            new ThrowingDbContext(),
            new StubPasswordHasher(),
            new StubTokenService(),
            new RegisterRequestValidator(),
            new LoginRequestValidator(),
            TimeProvider.System);

        var exception = await Assert.ThrowsAsync<AppValidationException>(() =>
            service.RegisterAsync(new RegisterRequest("ada@example.com", "Ada", "weak")));

        Assert.Contains("password", exception.Errors.Keys);
    }

    [Fact]
    public async Task AuthService_RefreshWithMissingToken_ThrowsUnauthorizedException()
    {
        var service = new AuthService(
            new ThrowingDbContext(),
            new StubPasswordHasher(),
            new StubTokenService(),
            new RegisterRequestValidator(),
            new LoginRequestValidator(),
            TimeProvider.System);

        await Assert.ThrowsAsync<UnauthorizedException>(() => service.RefreshAsync(null));
    }

    [Fact]
    public async Task MonitorService_CreateWithSsrfUrl_ThrowsAppValidationExceptionBeforeDbAccess()
    {
        var ssrfValidator = new SsrfUrlPreValidator();
        var service = new MonitorService(
            new ThrowingDbContext(),
            new CreateMonitorRequestValidator(ssrfValidator),
            new UpdateMonitorRequestValidator(ssrfValidator),
            TimeProvider.System);

        var exception = await Assert.ThrowsAsync<AppValidationException>(() =>
            service.CreateAsync(
                Guid.CreateVersion7(),
                new CreateMonitorRequest("Internal", "http://169.254.169.254/latest/meta-data/", "GET", 60, 10)));

        Assert.Contains("url", exception.Errors.Keys);
    }

    private sealed class ThrowingDbContext : IApplicationDbContext
    {
        public DbSet<User> Users => throw new InvalidOperationException("DB should not be called.");
        public DbSet<DomainMonitor> Monitors => throw new InvalidOperationException("DB should not be called.");
        public DbSet<MonitorCheck> MonitorChecks => throw new InvalidOperationException("DB should not be called.");
        public DbSet<Incident> Incidents => throw new InvalidOperationException("DB should not be called.");
        public DbSet<NotificationChannel> NotificationChannels => throw new InvalidOperationException("DB should not be called.");
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("DB should not be called.");
    }

    private sealed class StubPasswordHasher : IPasswordHashingService
    {
        public string HashPassword(User user, string password) => "stub_hash";
        public bool VerifyPassword(User user, string providedPassword) => true;
    }

    private sealed class StubTokenService : ITokenService
    {
        public AccessTokenResult CreateAccessToken(User user) => new("stub.jwt.token", 900);
        public RefreshTokenResult CreateRefreshToken(DateTimeOffset utcNow) => new("raw", "hash", utcNow.AddDays(7));
        public string HashRefreshToken(string rawToken) => "hash";
    }
}
