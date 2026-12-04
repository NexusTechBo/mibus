using MiBus.Infrastructure.Persistence;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class ShiftPersistenceTests(PostgresFixture database)
{
    private const string UniqueViolation = "23505";
    private const string CheckViolation = "23514";
    private const string ForeignKeyViolation = "23503";

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("shifts")]
    [InlineData("trips")]
    [InlineData("occupancy_reports")]
    public async Task AppRole_SeesOnlyTheShiftDataOfItsTenant(string table)
    {
        var a = await SeedShiftAsync();
        var b = await SeedShiftAsync();
        await using var connection = await database.OpenAppConnectionAsync(a.Fleet.TenantId, _ct);
        await using var unset = await database.OpenAppConnectionAsync(null, _ct);

        var rows = await TestData.ReadIdsAsync(connection, table, _ct);

        Assert.NotEmpty(rows);
        Assert.All(rows, row => Assert.Equal(a.Fleet.TenantId, row.TenantId));
        Assert.DoesNotContain(rows, row => row.TenantId == b.Fleet.TenantId);
        Assert.Empty(await TestData.ReadIdsAsync(unset, table, _ct));
    }

    [Fact]
    public async Task AppRole_CannotWriteShiftsOfAnotherTenant()
    {
        var a = await SeedShiftAsync();
        var b = await SeedShiftAsync();
        await using var connection = await database.OpenAppConnectionAsync(a.Fleet.TenantId, _ct);

        await using var update = new NpgsqlCommand("UPDATE shifts SET close_note = 'x' WHERE id = @id", connection);
        update.Parameters.AddWithValue("id", b.ShiftId);
        await using var insert = new NpgsqlCommand("""
            INSERT INTO occupancy_reports (id, tenant_id, shift_id, level, reported_at, created_at, updated_at)
            VALUES (gen_random_uuid(), @tenant, @shift, 'Full', now(), now(), now())
            """, connection);
        insert.Parameters.AddWithValue("tenant", b.Fleet.TenantId);
        insert.Parameters.AddWithValue("shift", b.ShiftId);

        Assert.Equal(0, await update.ExecuteNonQueryAsync(_ct));
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => insert.ExecuteNonQueryAsync(_ct))).SqlState);
    }

    [Fact]
    public async Task OneActiveShiftPerBusAndPerDriver_AndOneOpenTripPerShift()
    {
        var seeded = await SeedShiftAsync();
        var otherDriver = await database.AddDriverAsync(seeded.Fleet.TenantId, _ct);
        var otherBus = await database.AddBusAsync(seeded.Fleet, _ct);

        var sameBus = await Assert.ThrowsAsync<PostgresException>(() => InsertShiftAsync(seeded.Fleet, seeded.BusId, otherDriver.Id));
        var sameDriver = await Assert.ThrowsAsync<PostgresException>(() => InsertShiftAsync(seeded.Fleet, otherBus, seeded.DriverId));
        var secondOpenTrip = await Assert.ThrowsAsync<PostgresException>(() => InsertTripAsync(seeded, 2));
        var repeatedSequence = await Assert.ThrowsAsync<PostgresException>(() => InsertTripAsync(seeded, 1, ended: true));
        await database.ExecuteAsync(
            "UPDATE trips SET ended_at = now() WHERE shift_id = @id; UPDATE shifts SET status = 'Ended', ended_at = now() WHERE id = @id",
            seeded.ShiftId,
            _ct);
        await InsertShiftAsync(seeded.Fleet, seeded.BusId, otherDriver.Id);

        Assert.Equal((UniqueViolation, "ix_shifts_bus_id_active"), (sameBus.SqlState, sameBus.ConstraintName));
        Assert.Equal((UniqueViolation, "ix_shifts_driver_id_active"), (sameDriver.SqlState, sameDriver.ConstraintName));
        Assert.Equal((UniqueViolation, "ix_trips_shift_id_open"), (secondOpenTrip.SqlState, secondOpenTrip.ConstraintName));
        Assert.Equal((UniqueViolation, "ix_trips_shift_id_sequence"), (repeatedSequence.SqlState, repeatedSequence.ConstraintName));
    }

    [Theory]
    [InlineData("UPDATE shifts SET ended_at = now() WHERE id = @id", "ck_shifts_ended_at")]
    [InlineData("UPDATE shifts SET status = 'Ended' WHERE id = @id", "ck_shifts_ended_at")]
    [InlineData("UPDATE shifts SET status = 'Paused', ended_at = now() WHERE id = @id", "ck_shifts_status")]
    [InlineData("UPDATE shifts SET status = 'Ended', ended_at = started_at - interval '1 minute' WHERE id = @id", "ck_shifts_period")]
    [InlineData("UPDATE trips SET distance_m = -1 WHERE shift_id = @id", "ck_trips_distance_m")]
    [InlineData("UPDATE trips SET direction = 'Sideways' WHERE shift_id = @id", "ck_trips_direction")]
    public async Task CheckConstraints_KeepTheShiftConsistent(string sql, string constraint)
    {
        var seeded = await SeedShiftAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => database.ExecuteAsync(sql, seeded.ShiftId, _ct));

        Assert.Equal((CheckViolation, constraint), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task CompositeForeignKeys_PreventMixingTenants()
    {
        var a = await SeedShiftAsync();
        var b = await SeedShiftAsync();
        var foreignBus = await database.AddBusAsync(b.Fleet, _ct);
        var foreignDriver = await database.AddDriverAsync(b.Fleet.TenantId, _ct);

        var ownDriver = await database.AddDriverAsync(a.Fleet.TenantId, _ct);
        var ownBus = await database.AddBusAsync(a.Fleet, _ct);

        var bus = await Assert.ThrowsAsync<PostgresException>(() => InsertShiftAsync(a.Fleet, foreignBus, ownDriver.Id));
        var driver = await Assert.ThrowsAsync<PostgresException>(() => InsertShiftAsync(a.Fleet, ownBus, foreignDriver.Id));
        var route = await Assert.ThrowsAsync<PostgresException>(() => database.ExecuteAsync(
            $"UPDATE trips SET route_id = '{b.Fleet.OutboundRouteId}' WHERE shift_id = @id", a.ShiftId, _ct));

        Assert.Equal((ForeignKeyViolation, "fk_shifts_buses_tenant_id_bus_id"), (bus.SqlState, bus.ConstraintName));
        Assert.Equal((ForeignKeyViolation, "fk_shifts_drivers_tenant_id_driver_id"), (driver.SqlState, driver.ConstraintName));
        Assert.Equal((ForeignKeyViolation, "fk_trips_routes_tenant_id_route_id"), (route.SqlState, route.ConstraintName));
    }

    [Fact]
    public async Task OpenTrip_RequiresAnActiveShift_InBothDirections()
    {
        var seeded = await SeedShiftAsync();
        var other = await SeedShiftAsync();
        await database.ExecuteAsync(
            "UPDATE trips SET ended_at = now() WHERE shift_id = @id; UPDATE shifts SET status = 'Ended', ended_at = now() WHERE id = @id",
            other.ShiftId,
            _ct);

        var endingWithOpenTrip = await Assert.ThrowsAsync<PostgresException>(() => database.ExecuteAsync(
            "UPDATE shifts SET status = 'ForceClosed', ended_at = now() WHERE id = @id", seeded.ShiftId, _ct));
        var openTripOnEndedShift = await Assert.ThrowsAsync<PostgresException>(() => InsertTripAsync(other, 2));
        var reopenedTrip = await Assert.ThrowsAsync<PostgresException>(() => database.ExecuteAsync(
            "UPDATE trips SET ended_at = NULL WHERE shift_id = @id", other.ShiftId, _ct));

        Assert.All(
            new[] { endingWithOpenTrip, openTripOnEndedShift, reopenedTrip },
            error => Assert.Equal(DatabaseErrorCodes.ShiftClosed, error.SqlState));
        Assert.Equal("Active", await database.AdminScalarAsync<string>("SELECT status FROM shifts WHERE id = @id", seeded.ShiftId, _ct));
    }

    private async Task<SeededShift> SeedShiftAsync()
    {
        var fleet = await database.CreateFleetAsync(_ct);
        var busId = await database.AddBusAsync(fleet, _ct);
        var driver = await database.AddDriverAsync(fleet.TenantId, _ct);
        var shiftId = await InsertShiftAsync(fleet, busId, driver.Id);
        var seeded = new SeededShift(fleet, busId, driver.Id, shiftId);
        await InsertTripAsync(seeded, 1);
        await using var report = database.Admin.CreateCommand("""
            INSERT INTO occupancy_reports (id, tenant_id, shift_id, level, reported_at, created_at, updated_at)
            VALUES (gen_random_uuid(), @tenant, @shift, 'Seats', now(), now(), now())
            """);
        report.Parameters.AddWithValue("tenant", fleet.TenantId);
        report.Parameters.AddWithValue("shift", shiftId);
        await report.ExecuteNonQueryAsync(_ct);
        return seeded;
    }

    private async Task<Guid> InsertShiftAsync(TrackingFleet fleet, Guid busId, Guid driverId)
    {
        var id = Guid.CreateVersion7();
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO shifts (id, tenant_id, line_id, bus_id, driver_id, started_at, status, created_at, updated_at)
            VALUES (@id, @tenant, @line, @bus, @driver, now(), 'Active', now(), now())
            """);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", fleet.TenantId);
        command.Parameters.AddWithValue("line", fleet.LineId);
        command.Parameters.AddWithValue("bus", busId);
        command.Parameters.AddWithValue("driver", driverId);
        await command.ExecuteNonQueryAsync(_ct);
        return id;
    }

    private async Task InsertTripAsync(SeededShift shift, int sequence, bool ended = false)
    {
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO trips (id, tenant_id, shift_id, sequence, direction, route_id, started_at, ended_at, created_at, updated_at)
            VALUES (gen_random_uuid(), @tenant, @shift, @sequence, 'Outbound', @route, now(), CASE WHEN @ended THEN now() END, now(), now())
            """);
        command.Parameters.AddWithValue("tenant", shift.Fleet.TenantId);
        command.Parameters.AddWithValue("shift", shift.ShiftId);
        command.Parameters.AddWithValue("sequence", sequence);
        command.Parameters.AddWithValue("route", shift.Fleet.OutboundRouteId);
        command.Parameters.AddWithValue("ended", ended);
        await command.ExecuteNonQueryAsync(_ct);
    }

    private sealed record SeededShift(TrackingFleet Fleet, Guid BusId, Guid DriverId, Guid ShiftId);
}
