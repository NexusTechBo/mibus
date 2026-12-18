using System.Globalization;
using MiBus.Application.Alerts;
using MiBus.Infrastructure.Tracking.History;
using MiBus.IntegrationTests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MiBus.IntegrationTests.Alerts;

public sealed class AlertPersistenceTests(PostgresFixture database) : IAsyncDisposable
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly ServiceProvider _services = database.CreateServices();

    [Theory]
    [InlineData("alerts", "closed_at,close_reason,peak_off_route_m,acknowledged_by_user_id,acknowledged_at,note,updated_at")]
    [InlineData("alert_settings", "off_route_enabled,off_route_m,off_route_minutes,stopped_enabled,stopped_minutes,terminal_radius_m,no_signal_enabled,no_signal_minutes,updated_at")]
    public async Task AppRole_ReadsInsertsAndUpdatesOnlyTheMutableColumns_AndCannotDelete(string table, string updatable)
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT has_table_privilege('mibus_app', c.oid, 'SELECT'), has_table_privilege('mibus_app', c.oid, 'INSERT'),
                   has_table_privilege('mibus_app', c.oid, 'UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER'),
                   (SELECT string_agg(a.attname, ',' ORDER BY a.attnum) FROM pg_attribute a
                    WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
                      AND has_column_privilege('mibus_app', c.oid, a.attnum, 'UPDATE')),
                   has_table_privilege('mibus_public', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
                     OR has_any_column_privilege('mibus_public', c.oid, 'SELECT, INSERT, UPDATE'),
                   (SELECT string_agg(p.policyname || ':' || p.cmd, ',' ORDER BY p.policyname) FROM pg_policies p WHERE p.tablename = c.relname)
            FROM pg_class c WHERE c.relname = @table AND c.relnamespace = 'public'::regnamespace
            """);
        command.Parameters.AddWithValue("table", table);
        await using var reader = await command.ExecuteReaderAsync(_ct);
        await reader.ReadAsync(_ct);

        Assert.Equal((true, true, false), (reader.GetBoolean(0), reader.GetBoolean(1), reader.GetBoolean(2)));
        Assert.Equal(updatable.Split(',').Order(), reader.GetString(3).Split(',').Order());
        Assert.False(reader.GetBoolean(4));
        Assert.Equal("tenant_isolation_insert:INSERT,tenant_isolation_select:SELECT,tenant_isolation_update:UPDATE", reader.GetString(5));
    }

    [Fact]
    public async Task AppRole_DoesNotSeeNorTouchAlertsOfAnotherCentral()
    {
        var own = await database.SeedTenantAsync(_ct);
        var other = await database.SeedTenantAsync(_ct);
        var shift = await InsertShiftAsync(other);
        var alert = await InsertAlertAsync(other, shift, closed: false, DateTimeOffset.UtcNow);
        await using var connection = await database.OpenAppConnectionAsync(own.TenantId, _ct);

        await using var select = new NpgsqlCommand("SELECT count(*) FROM alerts WHERE id = @id", connection);
        select.Parameters.AddWithValue("id", alert);
        await using var update = new NpgsqlCommand("UPDATE alerts SET note = 'x', updated_at = now() WHERE id = @id", connection);
        update.Parameters.AddWithValue("id", alert);
        await using var insert = new NpgsqlCommand("""
            INSERT INTO alerts (id, tenant_id, line_id, bus_id, driver_id, shift_id, type, started_at, opened_at, created_at, updated_at)
            VALUES (gen_random_uuid(), @tenant, @line, @bus, @driver, @shift, 'NoSignal', now(), now(), now(), now())
            """, connection);
        insert.Parameters.AddWithValue("tenant", other.TenantId);
        insert.Parameters.AddWithValue("line", other.LineId);
        insert.Parameters.AddWithValue("bus", other.BusId);
        insert.Parameters.AddWithValue("driver", other.DriverId);
        insert.Parameters.AddWithValue("shift", shift);
        await using var delete = new NpgsqlCommand("DELETE FROM alerts WHERE id = @id", connection);
        delete.Parameters.AddWithValue("id", alert);
        await using var changeType = new NpgsqlCommand("UPDATE alerts SET type = 'Stopped' WHERE id = @id", connection);
        changeType.Parameters.AddWithValue("id", alert);

        Assert.Equal(0L, await select.ExecuteScalarAsync(_ct));
        Assert.Equal(0, await update.ExecuteNonQueryAsync(_ct));
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => insert.ExecuteNonQueryAsync(_ct))).SqlState);
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync(_ct))).SqlState);
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => changeType.ExecuteNonQueryAsync(_ct))).SqlState);
    }

    [Fact]
    public async Task AShift_HasAtMostOneOpenAlertPerType_ButAnyNumberOfClosedOnes()
    {
        var seeded = await database.SeedTenantAsync(_ct);
        var shift = await InsertShiftAsync(seeded);
        var now = DateTimeOffset.UtcNow;
        await InsertAlertAsync(seeded, shift, closed: true, now.AddMinutes(-20));
        await InsertAlertAsync(seeded, shift, closed: true, now.AddMinutes(-10));
        await InsertAlertAsync(seeded, shift, closed: false, now);

        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => InsertAlertAsync(seeded, shift, closed: false, now));

        Assert.Equal((PostgresErrorCodes.UniqueViolation, "ix_alerts_shift_id_type_open"), (duplicate.SqlState, duplicate.ConstraintName));
    }

    [Fact]
    public async Task TheAlertList_UnderRls_ReadsTheNewestThroughTheTenantOpenedAtIndex()
    {
        var seeded = await database.SeedTenantAsync(_ct);
        var shift = await InsertShiftAsync(seeded);
        await using (var ballast = database.Admin.CreateCommand("""
            INSERT INTO alerts (id, tenant_id, line_id, bus_id, driver_id, shift_id, type, started_at, opened_at, closed_at, close_reason, created_at, updated_at)
            SELECT gen_random_uuid(), @tenant, @line, @bus, @driver, @shift, 'NoSignal',
                   now() - g * interval '1 minute', now() - g * interval '1 minute', now() - g * interval '1 minute' + interval '30 seconds',
                   'Resolved', now(), now()
            FROM generate_series(1, 5000) AS g
            """))
        {
            ballast.Parameters.AddWithValue("tenant", seeded.TenantId);
            ballast.Parameters.AddWithValue("line", seeded.LineId);
            ballast.Parameters.AddWithValue("bus", seeded.BusId);
            ballast.Parameters.AddWithValue("driver", seeded.DriverId);
            ballast.Parameters.AddWithValue("shift", shift);
            await ballast.ExecuteNonQueryAsync(_ct);
        }

        await database.AnalyzeAsync(_ct, "alerts", "lines", "buses", "drivers", "users");
        await using var scope = _services.CreateTenantScope(seeded.TenantId);
        var db = scope.AppDb();
        await db.Database.OpenConnectionAsync(_ct);
        await using var command = AlertQueries.List(db, new AlertListQuery()).Take(20).CreateDbCommand();

        var plan = await QueryPlans.ExplainAsync(command, _ct, QueryPlans.NoSeqScan);

        QueryPlans.AssertIndexAccess(plan, "alerts", "ix_alerts_tenant_id_opened_at");
        Assert.DoesNotContain("Seq Scan", plan, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheTripConditionsQuery_UnderRls_UsesTheTripIndexAndPrunesPartitions()
    {
        var now = DateTimeOffset.UtcNow;
        var nextMonths = Enumerable.Range(1, 2)
            .Select(i => "positions_p" + new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(i).ToString("yyyy_MM", CultureInfo.InvariantCulture))
            .ToList();
        var sql = PositionHistoryQueries.TripConditionsSql
            .Replace("@trip_ids", $"ARRAY['{Guid.NewGuid()}'::uuid, '{Guid.NewGuid()}'::uuid]", StringComparison.Ordinal)
            .Replace("@since", $"'{now.AddMinutes(-12):O}'::timestamptz", StringComparison.Ordinal)
            .Replace("@until", $"'{now.AddMinutes(1):O}'::timestamptz", StringComparison.Ordinal)
            .Replace("@off_route_m", "300", StringComparison.Ordinal)
            .Replace("@stopped_tolerance_m", "50", StringComparison.Ordinal);
        await database.AnalyzeAsync(_ct, "positions");
        await using var connection = await database.OpenAppConnectionAsync(Guid.NewGuid(), _ct);
        await using var explain = new NpgsqlCommand(sql, connection);

        var text = await QueryPlans.ExplainAsync(explain, _ct, QueryPlans.NoSeqScan);

        Assert.Contains("trip_id_recorded_at_idx", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Seq Scan", text, StringComparison.Ordinal);
        Assert.All(nextMonths, partition => Assert.DoesNotContain(partition, text, StringComparison.Ordinal));
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private async Task<Guid> InsertShiftAsync(SeededTenant seeded)
    {
        var id = Guid.CreateVersion7();
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO shifts (id, tenant_id, line_id, bus_id, driver_id, started_at, status, created_at, updated_at)
            VALUES (@id, @tenant, @line, @bus, @driver, now() - interval '5 days', 'Active', now(), now())
            """);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", seeded.TenantId);
        command.Parameters.AddWithValue("line", seeded.LineId);
        command.Parameters.AddWithValue("bus", seeded.BusId);
        command.Parameters.AddWithValue("driver", seeded.DriverId);
        await command.ExecuteNonQueryAsync(_ct);
        return id;
    }

    private async Task<Guid> InsertAlertAsync(SeededTenant seeded, Guid shift, bool closed, DateTimeOffset openedAt)
    {
        var id = Guid.CreateVersion7();
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO alerts (id, tenant_id, line_id, bus_id, driver_id, shift_id, type, started_at, opened_at, closed_at, close_reason, created_at, updated_at)
            VALUES (@id, @tenant, @line, @bus, @driver, @shift, 'OffRoute', @opened, @opened,
                    CASE WHEN @closed THEN @opened END, CASE WHEN @closed THEN 'Resolved' END, now(), now())
            """);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", seeded.TenantId);
        command.Parameters.AddWithValue("line", seeded.LineId);
        command.Parameters.AddWithValue("bus", seeded.BusId);
        command.Parameters.AddWithValue("driver", seeded.DriverId);
        command.Parameters.AddWithValue("shift", shift);
        command.Parameters.AddWithValue("opened", openedAt);
        command.Parameters.AddWithValue("closed", closed);
        await command.ExecuteNonQueryAsync(_ct);
        return id;
    }
}
