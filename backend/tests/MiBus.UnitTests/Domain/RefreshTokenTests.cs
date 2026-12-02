using System.Security.Cryptography;
using MiBus.Domain.Identity;

namespace MiBus.UnitTests.Domain;

public sealed class RefreshTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 14, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(2);

    [Fact]
    public void StartFamily_UsesItsOwnIdAsFamily_AndSlidingExpiry()
    {
        var token = PanelToken();

        Assert.Equal(token.Id, token.FamilyId);
        Assert.Equal(Now.AddHours(12), token.ExpiresAt);
        Assert.Equal(Now.AddDays(7), token.AbsoluteExpiresAt);
        Assert.Equal(RefreshTokenUse.Active, token.ClassifyUse(Now.AddHours(11), null, Grace));
        Assert.Equal(RefreshTokenUse.Expired, token.ClassifyUse(Now.AddHours(12), null, Grace));
    }

    [Fact]
    public void Successor_KeepsFamilyAndNeverOutlivesTheAbsoluteExpiry()
    {
        var token = PanelToken();

        var early = token.Successor(Hash(), Now.AddDays(1), TimeSpan.FromHours(12));
        var late = token.Successor(Hash(), Now.AddDays(6).AddHours(20), TimeSpan.FromHours(12));

        Assert.Equal(token.FamilyId, early.FamilyId);
        Assert.NotEqual(token.Id, early.Id);
        Assert.Equal(Now.AddDays(1).AddHours(12), early.ExpiresAt);
        Assert.Equal(token.AbsoluteExpiresAt, late.ExpiresAt);
        Assert.Equal(RefreshTokenUse.Expired, late.ClassifyUse(Now.AddDays(7), null, Grace));
    }

    [Fact]
    public void RotatedPanelToken_IsAlwaysAReplay()
    {
        var token = Rotated(PanelToken(), Now);

        Assert.Equal(RefreshTokenUse.Replayed, token.ClassifyUse(Now.AddSeconds(5), null, Grace));
    }

    [Theory]
    [InlineData(0, "phone-1", RefreshTokenUse.ReplayedWithinGrace)]
    [InlineData(120, "phone-1", RefreshTokenUse.ReplayedWithinGrace)]
    [InlineData(121, "phone-1", RefreshTokenUse.Replayed)]
    [InlineData(30, "phone-2", RefreshTokenUse.Replayed)]
    [InlineData(30, null, RefreshTokenUse.Replayed)]
    public void RotatedDriverToken_HasGraceOnlyOnTheSameDeviceForTwoMinutes(int secondsAfterRotation, string? deviceId, RefreshTokenUse expected)
    {
        var token = Rotated(DriverToken("phone-1"), Now);

        Assert.Equal(expected, token.ClassifyUse(Now.AddSeconds(secondsAfterRotation), deviceId, Grace));
    }

    [Fact]
    public void RevokedToken_IsRevokedEvenWithinGrace()
    {
        var token = DriverToken("phone-1");
        typeof(RefreshToken).GetProperty(nameof(RefreshToken.RotatedAt))!.SetValue(token, (DateTimeOffset?)Now);
        typeof(RefreshToken).GetProperty(nameof(RefreshToken.RevokedAt))!.SetValue(token, (DateTimeOffset?)Now);

        Assert.Equal(RefreshTokenUse.Revoked, token.ClassifyUse(Now.AddSeconds(10), "phone-1", Grace));
    }

    [Fact]
    public void StartFamily_RejectsInvalidHashesAndLifetimes()
    {
        Assert.Throws<ArgumentException>(() => RefreshToken.StartFamily(
            TokenSubjectType.User, Guid.NewGuid(), null, null, "stamp", new byte[16], Now, TimeSpan.FromHours(1), TimeSpan.FromDays(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => RefreshToken.StartFamily(
            TokenSubjectType.User, Guid.NewGuid(), null, null, "stamp", Hash(), Now, TimeSpan.FromDays(2), TimeSpan.FromDays(1)));
    }

    private static RefreshToken PanelToken() => RefreshToken.StartFamily(
        TokenSubjectType.User, Guid.NewGuid(), Guid.NewGuid(), null, "stamp", Hash(), Now, TimeSpan.FromHours(12), TimeSpan.FromDays(7));

    private static RefreshToken DriverToken(string deviceId) => RefreshToken.StartFamily(
        TokenSubjectType.Driver, Guid.NewGuid(), Guid.NewGuid(), deviceId, "stamp", Hash(), Now, TimeSpan.FromDays(30), TimeSpan.FromDays(365));

    private static RefreshToken Rotated(RefreshToken token, DateTimeOffset rotatedAt)
    {
        typeof(RefreshToken).GetProperty(nameof(RefreshToken.RotatedAt))!.SetValue(token, (DateTimeOffset?)rotatedAt);
        return token;
    }

    private static byte[] Hash() => RandomNumberGenerator.GetBytes(RefreshToken.TokenHashLength);
}
