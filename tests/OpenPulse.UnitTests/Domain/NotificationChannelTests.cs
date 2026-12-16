using OpenPulse.Domain.Common;
using OpenPulse.Domain.Entities;
using OpenPulse.Domain.Enums;

namespace OpenPulse.UnitTests.Domain;

public sealed class NotificationChannelTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_DefaultsToDisabledWithEmptyJsonObject()
    {
        var userId = Guid.CreateVersion7();
        var channel = NotificationChannel.Create(
            userId,
            "Ops Discord",
            NotificationChannelType.Discord,
            null,
            FixedNow);

        Assert.NotEqual(Guid.Empty, channel.Id);
        Assert.Equal(userId, channel.UserId);
        Assert.Equal("Ops Discord", channel.Name);
        Assert.Equal(NotificationChannelType.Discord, channel.ChannelType);
        Assert.Equal("{}", channel.ConfigurationJson);
        Assert.False(channel.IsEnabled);

        channel.Enable(FixedNow.AddMinutes(1));
        Assert.True(channel.IsEnabled);

        channel.Disable(FixedNow.AddMinutes(2));
        Assert.False(channel.IsEnabled);
    }

    [Fact]
    public void Create_WithUnsupportedChannelType_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() =>
            NotificationChannel.Create(
                Guid.CreateVersion7(),
                "Invalid",
                (NotificationChannelType)99,
                "{}",
                FixedNow));
    }
}
