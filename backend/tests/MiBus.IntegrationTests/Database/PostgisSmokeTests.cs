using Npgsql;
using Testcontainers.PostgreSql;

namespace MiBus.IntegrationTests.Database;

public sealed class PostgisSmokeTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder(PostgisImage.Name).Build();

    public async ValueTask InitializeAsync() =>
        await _postgres.StartAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    public async Task PostgisExtension_IsAvailable()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var dataSource = NpgsqlDataSource.Create(_postgres.GetConnectionString());
        await using var command = dataSource.CreateCommand("SELECT postgis_full_version()");

        var version = await command.ExecuteScalarAsync(cancellationToken) as string;

        Assert.NotNull(version);
        Assert.Contains("POSTGIS=", version, StringComparison.Ordinal);
    }
}
