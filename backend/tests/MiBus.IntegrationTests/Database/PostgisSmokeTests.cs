namespace MiBus.IntegrationTests.Database;

public sealed class PostgisSmokeTests(PostgresFixture database)
{
    [Fact]
    public async Task PostgisExtension_IsAvailable()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var command = database.Admin.CreateCommand("SELECT postgis_full_version()");

        var version = await command.ExecuteScalarAsync(cancellationToken) as string;

        Assert.NotNull(version);
        Assert.Contains("POSTGIS=", version, StringComparison.Ordinal);
    }
}
