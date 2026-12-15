using MiBus.Application.Identity.Login;

namespace MiBus.UnitTests.Identity;

public sealed class SessionExpirySecondsTests
{
    private static readonly DateTimeOffset Expires = new(2026, 12, 14, 12, 15, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, 900)]
    [InlineData(500, 899)]
    [InlineData(899_999, 0)]
    [InlineData(900_000, 0)]
    [InlineData(1_000_000, 0)]
    public void SecondsUntil_RoundsDownAndNeverGoesNegative(int millisecondsAfterIssue, int expected)
    {
        var now = Expires.AddSeconds(-900).AddMilliseconds(millisecondsAfterIssue);

        Assert.Equal(expected, PanelAccounts.SecondsUntil(Expires, now));
    }
}
