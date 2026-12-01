using MiBus.Infrastructure.Persistence;
using MiBus.IntegrationTests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class ConnectionPoolTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    private string SinglePooledConnection(bool noResetOnClose = false) =>
        new NpgsqlConnectionStringBuilder(database.AppConnectionString)
        {
            MaxPoolSize = 1,
            NoResetOnClose = noResetOnClose,
        }.ConnectionString;

    [Fact]
    public async Task SinglePhysicalConnection_TenantA_ThenAnonymous_ThenTenantB_NeverLeaks()
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        await using var services = database.CreateServices(SinglePooledConnection());

        var (pidA, linesA) = await ReadLinesAsync(services, a.TenantId);
        var (pidAnonymous, linesAnonymous) = await ReadLinesAsync(services, null);
        var (pidB, linesB) = await ReadLinesAsync(services, b.TenantId);

        Assert.Equal(pidA, pidAnonymous);
        Assert.Equal(pidA, pidB);
        Assert.Contains(a.LineId, linesA);
        Assert.All(linesA, line => Assert.NotEqual(b.LineId, line));
        Assert.Empty(linesAnonymous);
        Assert.Contains(b.LineId, linesB);
        Assert.DoesNotContain(a.LineId, linesB);
    }

    [Fact]
    public async Task ConnectionReturnedToPool_HasItsTenantSettingReset()
    {
        var a = await database.SeedTenantAsync(_ct);
        await using var services = database.CreateServices(SinglePooledConnection());
        var (pidA, _) = await ReadLinesAsync(services, a.TenantId);
        var dataSource = services.GetRequiredKeyedService<NpgsqlDataSource>("App");

        await using var raw = await dataSource.OpenConnectionAsync(_ct);
        await using var command = new NpgsqlCommand(
            "SELECT pg_backend_pid(), current_setting('app.tenant_id', true)", raw);
        await using var reader = await command.ExecuteReaderAsync(_ct);
        await reader.ReadAsync(_ct);

        Assert.Equal(pidA, reader.GetInt32(0));
        Assert.True(reader.IsDBNull(1) || reader.GetString(1).Length == 0);
    }

    [Fact]
    public async Task AppConnectionString_WithNoResetOnClose_IsRejected()
    {
        await using var services = database.CreateServices(SinglePooledConnection(noResetOnClose: true));
        await using var scope = services.CreateTenantScope(Guid.CreateVersion7());

        var error = Assert.Throws<InvalidOperationException>(() => scope.AppDb().Lines.ToList());

        Assert.Contains("No Reset On Close", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutResetOnClose_SessionSettingWouldLeakToTheNextUser()
    {
        await using var dataSource = NpgsqlDataSource.Create(SinglePooledConnection(noResetOnClose: true));
        var tenant = Guid.CreateVersion7().ToString();

        await using (var first = await dataSource.OpenConnectionAsync(_ct))
        {
            await using var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, false)", first);
            set.Parameters.AddWithValue("t", tenant);
            await set.ExecuteNonQueryAsync(_ct);
        }

        await using var second = await dataSource.OpenConnectionAsync(_ct);
        await using var read = new NpgsqlCommand("SELECT current_setting('app.tenant_id', true)", second);

        Assert.Equal(tenant, await read.ExecuteScalarAsync(_ct));
    }

    private async Task<(int Pid, List<Guid> Lines)> ReadLinesAsync(ServiceProvider services, Guid? tenantId)
    {
        await using var scope = services.CreateTenantScope(tenantId);
        var db = scope.AppDb();
        await db.Database.OpenConnectionAsync(_ct);
        try
        {
            var pid = await db.Database.SqlQuery<int>($"SELECT pg_backend_pid() AS \"Value\"").SingleAsync(_ct);
            var lines = await db.Lines.IgnoreQueryFilters().Select(l => l.Id).ToListAsync(_ct);
            return (pid, lines);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
