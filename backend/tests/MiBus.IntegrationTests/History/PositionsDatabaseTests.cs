using System.Globalization;
using MiBus.Application.Platform.Maintenance;
using MiBus.Infrastructure.Persistence;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Worker;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MiBus.IntegrationTests.History;

public sealed class PositionsDatabaseTests(PostgresFixture database)
{
    private const string InsertSql = """
        INSERT INTO positions (tenant_id, bus_id, shift_id, trip_id, recorded_at, received_at, geom, accuracy_m)
        VALUES (@tenant, @bus, gen_random_uuid(), gen_random_uuid(), @at, @at, ST_SetSRID(ST_MakePoint(-66.157, -17.39), 4326), 5)
        """;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Migration_CreatesTheCurrentMonthAndTheNextTwo_WithForcedRlsAndNoGrants()
    {
        var month = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var expected = Enumerable.Range(0, 3).Select(i => PartitionName(month.AddMonths(i))).ToList();
        await using var command = database.Admin.CreateCommand("""
            SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity,
                   has_table_privilege('mibus_app', c.oid, 'SELECT, INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER')
                     OR has_table_privilege('mibus_platform', c.oid, 'SELECT, INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER')
                     OR has_table_privilege('mibus_public', c.oid, 'SELECT, INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER'),
                   (SELECT count(*) FROM pg_policies p WHERE p.tablename = c.relname),
                   pg_get_userbyid(c.relowner)
            FROM pg_inherits i JOIN pg_class c ON c.oid = i.inhrelid
            WHERE i.inhparent = 'positions'::regclass
            """);
        var partitions = new Dictionary<string, (bool Rls, bool Force, bool Granted, long Policies, string Owner)>();
        await using (var reader = await command.ExecuteReaderAsync(_ct))
        {
            while (await reader.ReadAsync(_ct))
            {
                partitions[reader.GetString(0)] = (reader.GetBoolean(1), reader.GetBoolean(2), reader.GetBoolean(3), reader.GetInt64(4), reader.GetString(5));
            }
        }

        foreach (var name in expected)
        {
            Assert.True(partitions.TryGetValue(name, out var partition), $"Falta la partición {name}.");
            Assert.Equal((true, true, false, 0L, DatabaseRoles.Migrator), partition);
        }
    }

    [Fact]
    public async Task ParentTable_HasForcedRls_AppendOnlyForTheApp_AndNothingForPlatformOrPublic()
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT c.relrowsecurity, c.relforcerowsecurity, c.relkind::text,
                   has_table_privilege('mibus_app', c.oid, 'SELECT'), has_table_privilege('mibus_app', c.oid, 'INSERT'),
                   has_table_privilege('mibus_app', c.oid, 'UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER'),
                   has_table_privilege('mibus_platform', c.oid, 'SELECT, INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER')
                     OR has_any_column_privilege('mibus_platform', c.oid, 'SELECT, INSERT, UPDATE'),
                   has_table_privilege('mibus_public', c.oid, 'SELECT, INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER')
                     OR has_any_column_privilege('mibus_public', c.oid, 'SELECT, INSERT, UPDATE'),
                   (SELECT string_agg(p.policyname || ':' || p.cmd, ',' ORDER BY p.policyname) FROM pg_policies p WHERE p.tablename = 'positions')
            FROM pg_class c WHERE c.oid = 'positions'::regclass
            """);
        await using var reader = await command.ExecuteReaderAsync(_ct);
        await reader.ReadAsync(_ct);

        Assert.Equal((true, true, "p"), (reader.GetBoolean(0), reader.GetBoolean(1), reader.GetString(2)));
        Assert.Equal((true, true, false), (reader.GetBoolean(3), reader.GetBoolean(4), reader.GetBoolean(5)));
        Assert.False(reader.GetBoolean(6));
        Assert.False(reader.GetBoolean(7));
        Assert.Equal("tenant_isolation_insert:INSERT,tenant_isolation_select:SELECT", reader.GetString(8));
    }

    [Fact]
    public async Task AppRole_CannotInsertForAnotherTenant_NorSeeItsRows_NorTouchPartitionsDirectly()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var busB = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using (var asB = await database.OpenAppConnectionAsync(tenantB, _ct))
        {
            await ExecuteAsync(asB, InsertSql, tenantB, busB, now);
        }

        await using var asA = await database.OpenAppConnectionAsync(tenantA, _ct);
        var crossTenant = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(asA, InsertSql, tenantB, Guid.NewGuid(), now));
        await using var select = new NpgsqlCommand("SELECT count(*) FROM positions WHERE bus_id = @bus", asA);
        select.Parameters.AddWithValue("bus", busB);
        var visible = (long)(await select.ExecuteScalarAsync(_ct))!;
        await using var update = new NpgsqlCommand("UPDATE positions SET accuracy_m = 1 WHERE bus_id = @bus", asA);
        update.Parameters.AddWithValue("bus", busB);
        var updateError = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync(_ct));
        await using var direct = new NpgsqlCommand($"SELECT count(*) FROM {PartitionName(now.UtcDateTime)}", asA);
        var directError = await Assert.ThrowsAsync<PostgresException>(() => direct.ExecuteScalarAsync(_ct));

        Assert.Equal("42501", crossTenant.SqlState);
        Assert.Equal(0L, visible);
        Assert.Equal("42501", updateError.SqlState);
        Assert.Equal("42501", directError.SqlState);
        Assert.Equal(1L, await database.AdminScalarAsync<long>("SELECT count(*) FROM positions WHERE bus_id = @id", busB, _ct));
    }

    [Fact]
    public async Task MaintenanceFunction_CreatesMissingMonths_IsIdempotent_AndDropsOldPartitions()
    {
        await using (var migrator = new NpgsqlConnection(database.MigratorConnectionString))
        {
            await migrator.OpenAsync(_ct);
            await using var create = new NpgsqlCommand(
                "CREATE TABLE IF NOT EXISTS positions_p2020_01 PARTITION OF positions FOR VALUES FROM ('2020-01-01 00:00Z') TO ('2020-02-01 00:00Z')",
                migrator);
            await create.ExecuteNonQueryAsync(_ct);
        }

        await using var worker = database.CreateWorker(TimeProvider.System, RedisFixture.NewKeyPrefix());
        var first = await MaintainAsync(worker, 12);
        var second = await MaintainAsync(worker, 12);

        var lastMonth = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(12);
        Assert.Contains(new PartitionChange("dropped", "positions_p2020_01"), first);
        Assert.Empty(second);
        Assert.True(await RelationExistsAsync(PartitionName(lastMonth)));
        Assert.False(await RelationExistsAsync("positions_p2020_01"));
    }

    [Theory]
    [InlineData(0, 90)]
    [InlineData(13, 90)]
    [InlineData(2, 89)]
    [InlineData(2, 3651)]
    public async Task MaintenanceFunction_RejectsParametersOutOfRange(int monthsAhead, int retentionDays)
    {
        await using var platform = await database.OpenPlatformConnectionAsync(_ct);
        await using var command = new NpgsqlCommand($"SELECT * FROM {PositionPartitions.MaintenanceFunction}(@m, @r)", platform);
        command.Parameters.AddWithValue("m", monthsAhead);
        command.Parameters.AddWithValue("r", retentionDays);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(_ct));

        Assert.Equal("22023", error.SqlState);
    }

    [Theory]
    [InlineData(DatabaseRoles.App)]
    [InlineData(DatabaseRoles.Public)]
    public async Task MaintenanceFunction_OnlyThePlatformRoleCanRunIt(string role)
    {
        await using var command = database.Admin.CreateCommand(
            $"SELECT has_function_privilege(@role, '{PositionPartitions.MaintenanceFunction}(integer, integer)', 'EXECUTE'), " +
            $"has_function_privilege('{DatabaseRoles.Platform}', '{PositionPartitions.MaintenanceFunction}(integer, integer)', 'EXECUTE')");
        command.Parameters.AddWithValue("role", role);
        await using var reader = await command.ExecuteReaderAsync(_ct);
        await reader.ReadAsync(_ct);

        Assert.False(reader.GetBoolean(0));
        Assert.True(reader.GetBoolean(1));
    }

    [Fact]
    public async Task RefreshTokenPurge_DeletesOnlyTokensExpiredMoreThanADayAgo_AndThePolicyProtectsValidOnes()
    {
        var now = DateTimeOffset.UtcNow;
        var old = await InsertRefreshTokenAsync(now.AddDays(-3));
        var recent = await InsertRefreshTokenAsync(now.AddHours(-12));
        var valid = await InsertRefreshTokenAsync(now.AddDays(10));
        await using var worker = database.CreateWorker(TimeProvider.System, RedisFixture.NewKeyPrefix());

        await using (var scope = worker.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<PlatformMaintenanceService>().PurgeExpiredRefreshTokensAsync(2, _ct);
        }

        await using var platform = await database.OpenPlatformConnectionAsync(_ct);
        await using var delete = new NpgsqlCommand("DELETE FROM refresh_tokens WHERE id = ANY (@ids)", platform);
        delete.Parameters.AddWithValue("ids", new[] { recent, valid });
        var deletedRecent = await delete.ExecuteNonQueryAsync(_ct);

        Assert.Equal(0L, await CountTokenAsync(old));
        Assert.Equal(1L, await CountTokenAsync(recent));
        Assert.Equal(1L, await CountTokenAsync(valid));
        Assert.Equal(0, deletedRecent);
    }

    private async Task<IReadOnlyList<PartitionChange>> MaintainAsync(IServiceProvider worker, int monthsAhead)
    {
        await using var scope = worker.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PlatformMaintenanceService>()
            .MaintainPositionPartitionsAsync(monthsAhead, PositionPartitions.MinRetentionDays, _ct);
    }

    private async Task<Guid> InsertRefreshTokenAsync(DateTimeOffset expiresAt)
    {
        var id = Guid.CreateVersion7();
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO refresh_tokens (id, family_id, subject_type, subject_id, tenant_id, token_hash, security_stamp,
                                        created_at, expires_at, absolute_expires_at)
            VALUES (@id, gen_random_uuid(), 'Driver', gen_random_uuid(), NULL, decode(md5(random()::text) || md5(random()::text), 'hex'), 'stamp',
                    @expires - interval '30 days', @expires, @expires)
            """);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("expires", expiresAt);
        await command.ExecuteNonQueryAsync(_ct);
        return id;
    }

    private async Task<bool> RelationExistsAsync(string name)
    {
        await using var command = database.Admin.CreateCommand("SELECT to_regclass(@name) IS NOT NULL");
        command.Parameters.AddWithValue("name", "public." + name);
        return (bool)(await command.ExecuteScalarAsync(_ct))!;
    }

    private Task<long> CountTokenAsync(Guid id) =>
        database.AdminScalarAsync<long>("SELECT count(*) FROM refresh_tokens WHERE id = @id", id, _ct);

    private async Task ExecuteAsync(NpgsqlConnection connection, string sql, Guid tenant, Guid bus, DateTimeOffset at)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("tenant", tenant);
        command.Parameters.AddWithValue("bus", bus);
        command.Parameters.AddWithValue("at", at);
        await command.ExecuteNonQueryAsync(_ct);
    }

    private static string PartitionName(DateTime month) =>
        "positions_p" + month.ToString("yyyy_MM", CultureInfo.InvariantCulture);
}
