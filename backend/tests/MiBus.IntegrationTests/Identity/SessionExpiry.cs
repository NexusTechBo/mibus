namespace MiBus.IntegrationTests.Identity;

internal static class SessionExpiry
{
    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);

    public static void AssertMatchesAccessToken(DateTimeOffset sessionExpiresAt, int sessionExpiresInSeconds, DateTimeOffset issuedAt)
    {
        Assert.Equal(TimeSpan.Zero, sessionExpiresAt.Offset);
        Assert.InRange(sessionExpiresAt, issuedAt + AccessTokenLifetime - TimeSpan.FromSeconds(1), issuedAt + AccessTokenLifetime);
        AssertRemaining(sessionExpiresAt, sessionExpiresInSeconds, issuedAt);
    }

    public static void AssertRemaining(DateTimeOffset sessionExpiresAt, int sessionExpiresInSeconds, DateTimeOffset now) =>
        Assert.Equal((int)Math.Floor((sessionExpiresAt - now).TotalSeconds), sessionExpiresInSeconds);
}
