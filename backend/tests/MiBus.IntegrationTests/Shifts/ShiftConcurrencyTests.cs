using System.Net;
using MiBus.Application.Fleet;
using MiBus.Application.Shifts;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MiBus.IntegrationTests.Shifts;

public sealed class ShiftConcurrencyTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task SwitchSavedFirst_InvalidatesACloseLoadedBefore()
    {
        var (fleet, shiftId) = await SeedActiveShiftAsync();
        await using var services = database.CreateServices();
        await using var switching = services.CreateTenantScope(fleet.TenantId);
        await using var closing = services.CreateTenantScope(fleet.TenantId);
        var toSwitch = await LoadAsync(switching, shiftId);
        var toClose = await LoadAsync(closing, shiftId);

        toSwitch.SwitchDirection(Direction.Inbound, fleet.InboundRouteId, DateTimeOffset.UtcNow);
        switching.AppDb().Entry(toSwitch).Property(s => s.UpdatedAt).IsModified = true;
        await switching.AppDb().SaveChangesAsync(_ct);
        toClose.End(DateTimeOffset.UtcNow);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => closing.AppDb().SaveChangesAsync(_ct));
        Assert.Equal("Active:2:1", await StateAsync(shiftId));
    }

    [Fact]
    public async Task CloseSavedFirst_InvalidatesASwitchLoadedBefore()
    {
        var (fleet, shiftId) = await SeedActiveShiftAsync();
        await using var services = database.CreateServices();
        await using var switching = services.CreateTenantScope(fleet.TenantId);
        await using var closing = services.CreateTenantScope(fleet.TenantId);
        var toSwitch = await LoadAsync(switching, shiftId);
        var toClose = await LoadAsync(closing, shiftId);

        toClose.ForceClose(DateTimeOffset.UtcNow, null, "Cierre de prueba");
        await closing.AppDb().SaveChangesAsync(_ct);
        toSwitch.SwitchDirection(Direction.Inbound, fleet.InboundRouteId, DateTimeOffset.UtcNow);
        switching.AppDb().Entry(toSwitch).Property(s => s.UpdatedAt).IsModified = true;

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => switching.AppDb().SaveChangesAsync(_ct));
        Assert.Equal("ForceClosed:1:0", await StateAsync(shiftId));
    }

    [Fact]
    public async Task SuspensionCommittedWhileStarting_IsSeenByTheStart()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);
        var busId = await database.AddBusAsync(fleet, _ct);
        var driver = await database.AddDriverAsync(fleet.TenantId, _ct);
        var token = api.TokenFor(driver);
        await using var suspension = await BeginAdminAsync();
        await ExecuteAsync(suspension, "SELECT 1 FROM drivers WHERE id = @id FOR UPDATE; UPDATE drivers SET status = 'Suspended' WHERE id = @id", driver.Id);

        var start = client.PostAsDriverAsync("/driver/shifts", token, new { busId, direction = "Outbound" }, _ct);
        await WaitUntilBlockedByAsync(suspension.Connection);
        await suspension.Transaction.CommitAsync(_ct);
        using var response = await start;

        Assert.Equal("driver-unavailable", (await response.ExpectProblemAsync(HttpStatusCode.UnprocessableEntity, _ct)).GetProperty("type").GetString());
        Assert.Equal(0L, await database.AdminScalarAsync<long>("SELECT count(*) FROM shifts WHERE driver_id = @id", driver.Id, _ct));
    }

    [Fact]
    public async Task WorkshopCommittedWhileStarting_IsSeenByTheStart()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);
        var busId = await database.AddBusAsync(fleet, _ct);
        var driver = await database.AddDriverAsync(fleet.TenantId, _ct);
        await using var workshop = await BeginAdminAsync();
        await ExecuteAsync(workshop, "SELECT 1 FROM buses WHERE id = @id FOR UPDATE; UPDATE buses SET status = 'Workshop' WHERE id = @id", busId);

        var start = client.PostAsDriverAsync("/driver/shifts", api.TokenFor(driver), new { busId, direction = "Outbound" }, _ct);
        await WaitUntilBlockedByAsync(workshop.Connection);
        await workshop.Transaction.CommitAsync(_ct);
        using var response = await start;

        Assert.Equal("bus-unavailable", (await response.ExpectProblemAsync(HttpStatusCode.UnprocessableEntity, _ct)).GetProperty("type").GetString());
        Assert.Equal(0L, await database.AdminScalarAsync<long>("SELECT count(*) FROM shifts WHERE bus_id = @id", busId, _ct));
    }

    [Fact]
    public async Task SuspensionWaitingForAStart_ForceClosesTheShiftItCreated()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);
        var busId = await database.AddBusAsync(fleet, _ct);
        var driver = await database.AddDriverAsync(fleet.TenantId, _ct);
        var admin = await api.SignInAsAsync(client, fleet.TenantId, "TenantAdmin", _ct);
        DriverDetailResponse detail;
        using (var current = await client.GetAsAsync($"/admin/drivers/{driver.Id}", admin, _ct))
        {
            detail = await current.ExpectAsync<DriverDetailResponse>(HttpStatusCode.OK, _ct);
        }

        var shiftId = Guid.CreateVersion7();
        await using var starting = await BeginAdminAsync();
        await using (var command = new NpgsqlCommand("""
            SELECT 1 FROM drivers WHERE id = @driver FOR SHARE;
            INSERT INTO shifts (id, tenant_id, line_id, bus_id, driver_id, started_at, status, created_at, updated_at)
            VALUES (@shift, @tenant, @line, @bus, @driver, now(), 'Active', now(), now());
            INSERT INTO trips (id, tenant_id, shift_id, sequence, direction, route_id, started_at, created_at, updated_at)
            VALUES (gen_random_uuid(), @tenant, @shift, 1, 'Outbound', @route, now(), now(), now());
            """, starting.Connection, starting.Transaction))
        {
            command.Parameters.AddWithValue("driver", driver.Id);
            command.Parameters.AddWithValue("shift", shiftId);
            command.Parameters.AddWithValue("tenant", fleet.TenantId);
            command.Parameters.AddWithValue("line", fleet.LineId);
            command.Parameters.AddWithValue("bus", busId);
            command.Parameters.AddWithValue("route", fleet.OutboundRouteId);
            await command.ExecuteNonQueryAsync(_ct);
        }

        var suspend = client.PutLatestAsAsync($"/admin/drivers/{driver.Id}", admin, _ct, new
        {
            fullName = detail.FullName,
            ci = detail.Ci,
            phone = detail.Phone,
            licenseNumber = detail.LicenseNumber,
            licenseCategory = detail.LicenseCategory,
            licenseExpiresOn = detail.LicenseExpiresOn,
            status = "Suspended",
        });
        await WaitUntilBlockedByAsync(starting.Connection);
        await starting.Transaction.CommitAsync(_ct);
        using var response = await suspend;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ForceClosed:1:0", await StateAsync(shiftId));
    }

    [Fact]
    public async Task TwoSimultaneousTakeovers_OnlyOneWins()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var first = await api.StartDrivingAsync(client, _ct);
        var relief = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => database.AddDriverAsync(first.Fleet.TenantId, _ct)));

        var responses = await Task.WhenAll(relief.Select(driver => client.PostAsDriverAsync(
            "/driver/shifts", api.TokenFor(driver), new { busId = first.BusId, direction = "Outbound", takeover = true }, _ct)));

        var created = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
        Assert.InRange(created, 1, 2);
        if (created == 1)
        {
            var loser = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.Created);
            Assert.Equal("bus-in-shift", (await loser.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
        }
        else
        {
            Assert.Equal(1L, await database.AdminScalarAsync<long>(
                "SELECT count(*) FROM shifts WHERE bus_id = @id AND status = 'Replaced' AND id <> '" + first.Shift.Id + "'", first.BusId, _ct));
        }

        Assert.Equal(1L, await database.AdminScalarAsync<long>("SELECT count(*) FROM shifts WHERE bus_id = @id AND status = 'Active'", first.BusId, _ct));
        Assert.Equal("Replaced", await database.AdminScalarAsync<string>("SELECT status FROM shifts WHERE id = @id", first.Shift.Id, _ct));
        Assert.Equal(1L, await database.CountAuditAsync("shift.taken_over", first.Shift.Id, _ct));
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task TakeoverOfABusOfAnotherCentral_IsRejected()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var foreign = await api.StartDrivingAsync(client, _ct);
        var fleet = await database.CreateFleetAsync(_ct);
        var driver = await database.AddDriverAsync(fleet.TenantId, _ct);

        using var response = await client.PostAsDriverAsync(
            "/driver/shifts", api.TokenFor(driver), new { busId = foreign.BusId, direction = "Outbound", takeover = true }, _ct);

        Assert.True((await response.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("busId", out _));
        Assert.Equal("Active", await database.AdminScalarAsync<string>("SELECT status FROM shifts WHERE id = @id", foreign.Shift.Id, _ct));
    }

    [Fact]
    public async Task ChangingTheLineOfABusInShift_OrDeactivatingItsLine_IsRejected()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var otherLine = await database.CreateLineAsync(_ct, driving.Fleet.TenantId);
        var admin = await api.SignInAsAsync(client, driving.Fleet.TenantId, "TenantAdmin", _ct);
        BusResponse bus;
        using (var current = await client.GetAsAsync($"/admin/buses/{driving.BusId}", admin, _ct))
        {
            bus = await current.ExpectAsync<BusResponse>(HttpStatusCode.OK, _ct);
        }

        var line = await database.AdminScalarAsync<string>("SELECT code || '|' || name || '|' || color FROM lines WHERE id = @id", driving.Fleet.LineId, _ct);
        var (code, name, color) = (line!.Split('|')[0], line.Split('|')[1], line.Split('|')[2]);

        using var moved = await client.PutLatestAsAsync($"/admin/buses/{driving.BusId}", admin, _ct, new
        {
            lineId = otherLine.LineId,
            plate = bus.Plate,
            internalNumber = bus.InternalNumber,
            vehicleType = bus.VehicleType.ToString(),
            capacity = bus.Capacity,
            status = "Active",
        });
        using var deactivated = await client.PutLatestAsAsync($"/admin/lines/{driving.Fleet.LineId}", admin, _ct, new { code, name, color, active = false });
        using var renamed = await client.PutLatestAsAsync($"/admin/lines/{driving.Fleet.LineId}", admin, _ct, new { code, name = name + " B", color, active = true });

        var busProblem = await moved.ExpectProblemAsync(HttpStatusCode.Conflict, _ct);
        Assert.Equal("bus-in-shift", busProblem.GetProperty("type").GetString());
        Assert.Equal(bus.InternalNumber, busProblem.GetProperty("internalNumber").GetString());
        Assert.Equal("Chofer de Prueba", busProblem.GetProperty("driverName").GetString());
        var lineProblem = await deactivated.ExpectProblemAsync(HttpStatusCode.Conflict, _ct);
        Assert.Equal("line-has-active-shifts", lineProblem.GetProperty("type").GetString());
        Assert.Equal(1, lineProblem.GetProperty("activeShifts").GetInt32());
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal(driving.Fleet.LineId, await database.AdminScalarAsync<Guid>("SELECT line_id FROM buses WHERE id = @id", driving.BusId, _ct));
        Assert.True(await database.AdminScalarAsync<bool>("SELECT active FROM lines WHERE id = @id", driving.Fleet.LineId, _ct));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("-1")]
    public async Task History_RejectsNumericPeriods(string period)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);

        using var response = await client.GetWithAsync($"/driver/shifts?period={period}", _ct, bearer: driving.Token);

        var problem = await response.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
        Assert.Equal(
            DriverShiftService.InvalidPeriodMessage,
            problem.GetProperty("errors").GetProperty("period")[0].GetString());
    }

    private async Task<(TrackingFleet Fleet, Guid ShiftId)> SeedActiveShiftAsync()
    {
        var fleet = await database.CreateFleetAsync(_ct);
        var busId = await database.AddBusAsync(fleet, _ct);
        var driver = await database.AddDriverAsync(fleet.TenantId, _ct);
        await using var services = database.CreateServices();
        await using var scope = services.CreateTenantScope(fleet.TenantId);
        var shift = Shift.Start(fleet.LineId, busId, driver.Id, Direction.Outbound, fleet.OutboundRouteId, DateTimeOffset.UtcNow.AddMinutes(-5));
        scope.AppDb().Shifts.Add(shift);
        await scope.AppDb().SaveChangesAsync(_ct);
        return (fleet, shift.Id);
    }

    private Task<Shift> LoadAsync(AsyncServiceScope scope, Guid shiftId) =>
        scope.AppDb().Shifts.Include(s => s.Trips).SingleAsync(s => s.Id == shiftId, _ct);

    private async Task<string?> StateAsync(Guid shiftId) => await database.AdminScalarAsync<string>(
        "SELECT status || ':' || (SELECT count(*) FROM trips t WHERE t.shift_id = s.id) || ':' || " +
        "(SELECT count(*) FROM trips t WHERE t.shift_id = s.id AND t.ended_at IS NULL) FROM shifts s WHERE s.id = @id",
        shiftId,
        _ct);

    private async Task<AdminTransaction> BeginAdminAsync()
    {
        var connection = await database.Admin.OpenConnectionAsync(_ct);
        return new AdminTransaction(connection, await connection.BeginTransactionAsync(_ct));
    }

    private async Task ExecuteAsync(AdminTransaction admin, string sql, Guid id)
    {
        await using var command = new NpgsqlCommand(sql, admin.Connection, admin.Transaction);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync(_ct);
    }

    private async Task WaitUntilBlockedByAsync(NpgsqlConnection blocker)
    {
        for (var attempt = 0; attempt < 400; attempt++)
        {
            await using var command = database.Admin.CreateCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE pid <> @pid AND @pid = ANY (pg_blocking_pids(pid))");
            command.Parameters.AddWithValue("pid", blocker.ProcessID);
            if ((long)(await command.ExecuteScalarAsync(_ct))! > 0)
            {
                return;
            }

            await Task.Delay(25, _ct);
        }

        throw new TimeoutException("Ninguna conexión quedó esperando el bloqueo de la prueba.");
    }

    private sealed record AdminTransaction(NpgsqlConnection Connection, NpgsqlTransaction Transaction) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Transaction.DisposeAsync();
            await Connection.DisposeAsync();
        }
    }
}
