using OpenPulse.Domain.Common;
using OpenPulse.Domain.Entities;

namespace OpenPulse.UnitTests.Domain;

public sealed class UserTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithValidInputs_NormalizesEmailAndInitializesState()
    {
        var user = User.Create("  Ada.Lovelace@Example.COM  ", "hashed_pw_value", "  Ada Lovelace  ", FixedNow);

        Assert.NotEqual(Guid.Empty, user.Id);
        Assert.Equal("ada.lovelace@example.com", user.Email);
        Assert.Equal("hashed_pw_value", user.PasswordHash);
        Assert.Equal("Ada Lovelace", user.DisplayName);
        Assert.Null(user.RefreshTokenHash);
        Assert.Null(user.RefreshTokenExpiresAt);
        Assert.Equal(FixedNow, user.CreatedAt);
        Assert.Equal(FixedNow, user.UpdatedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-email")]
    [InlineData("@example.com")]
    [InlineData("user@")]
    [InlineData("a@b@c.com")]
    public void Create_WithInvalidEmail_ThrowsDomainException(string invalidEmail)
    {
        Assert.Throws<DomainException>(() =>
            User.Create(invalidEmail, "hashed_pw", "Ada", FixedNow));
    }

    [Fact]
    public void SetAndRevokeRefreshToken_UpdatesAndClearsTokenFields()
    {
        var user = User.Create("ada@example.com", "hashed_pw", "Ada", FixedNow);
        var expiresAt = FixedNow.AddDays(7);

        user.SetRefreshToken("sha256_refresh_hash", expiresAt, FixedNow.AddMinutes(1));
        Assert.Equal("sha256_refresh_hash", user.RefreshTokenHash);
        Assert.Equal(expiresAt, user.RefreshTokenExpiresAt);

        user.RevokeRefreshToken(FixedNow.AddMinutes(2));
        Assert.Null(user.RefreshTokenHash);
        Assert.Null(user.RefreshTokenExpiresAt);
        Assert.Equal(FixedNow.AddMinutes(2), user.UpdatedAt);
    }

    [Fact]
    public void SetRefreshToken_WithPastExpiration_ThrowsDomainException()
    {
        var user = User.Create("ada@example.com", "hashed_pw", "Ada", FixedNow);

        Assert.Throws<DomainException>(() =>
            user.SetRefreshToken("sha256_refresh_hash", FixedNow.AddMinutes(-1), FixedNow));
    }
}
