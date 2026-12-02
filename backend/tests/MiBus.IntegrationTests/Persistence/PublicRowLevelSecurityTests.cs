using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class PublicRowLevelSecurityTests(PostgresFixture database)
{
    private const double Longitude = -66.15;
    private const double Latitude = -17.38;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task PublicRole_SeesOnlyPublishedRoutesOfActiveLinesOfActiveCentrals()
    {
        var visible = await database.CreateLineAsync(_ct);
        var inactiveLine = await database.CreateLineAsync(_ct, tenantId: visible.TenantId, lineActive: false, code: "200");
        var suspended = await database.CreateLineAsync(_ct, tenantStatus: "Suspended");
        var wkt = RouteTestData.Wkt(RouteTestData.NorthwardLine(Longitude, Latitude, 1000));
        var landmark = ("Plaza", RouteTestData.PointWkt(Longitude, Latitude));

        var archived = await database.InsertRouteAsync(visible, "Outbound", "Archived", 1, wkt, _ct, landmark);
        var published = await database.InsertRouteAsync(visible, "Outbound", "Published", 2, wkt, _ct, landmark);
        var draft = await database.InsertRouteAsync(visible, "Inbound", "Draft", 1, wkt, _ct, landmark);
        var ofInactiveLine = await database.InsertRouteAsync(inactiveLine, "Outbound", "Published", 1, wkt, _ct, landmark);
        var ofSuspendedCentral = await database.InsertRouteAsync(suspended, "Outbound", "Published", 1, wkt, _ct, landmark);

        await using var connection = await database.OpenPublicConnectionAsync(_ct);
        var tenants = await IdsAsync(connection, "SELECT id FROM tenants");
        var lines = await IdsAsync(connection, "SELECT id FROM lines");
        var routes = await IdsAsync(connection, "SELECT id FROM routes");
        var landmarkRoutes = await IdsAsync(connection, "SELECT route_id FROM route_landmarks");

        Assert.Contains(visible.TenantId, tenants);
        Assert.DoesNotContain(suspended.TenantId, tenants);
        Assert.Contains(visible.LineId, lines);
        Assert.DoesNotContain(inactiveLine.LineId, lines);
        Assert.DoesNotContain(suspended.LineId, lines);
        Assert.Contains(published, routes);
        Assert.Contains(published, landmarkRoutes);
        foreach (var hidden in new[] { archived, draft, ofInactiveLine, ofSuspendedCentral })
        {
            Assert.DoesNotContain(hidden, routes);
            Assert.DoesNotContain(hidden, landmarkRoutes);
        }
    }

    [Fact]
    public async Task PublicRole_SuspendingTheCentralOrDeactivatingTheLine_HidesItsRoutesImmediately()
    {
        var line = await database.CreateLineAsync(_ct);
        var route = await database.InsertRouteAsync(
            line, "Outbound", "Published", 1, RouteTestData.Wkt(RouteTestData.NorthwardLine(Longitude, Latitude, 800)), _ct);
        await using var connection = await database.OpenPublicConnectionAsync(_ct);

        Assert.Contains(route, await IdsAsync(connection, "SELECT id FROM routes"));
        await database.ExecuteAsync("UPDATE lines SET active = false WHERE id = @id", line.LineId, _ct);
        Assert.DoesNotContain(route, await IdsAsync(connection, "SELECT id FROM routes"));
        await database.ExecuteAsync("UPDATE lines SET active = true WHERE id = @id", line.LineId, _ct);
        await database.ExecuteAsync("UPDATE tenants SET status = 'Suspended' WHERE id = @id", line.TenantId, _ct);
        Assert.DoesNotContain(route, await IdsAsync(connection, "SELECT id FROM routes"));
        Assert.DoesNotContain(line.LineId, await IdsAsync(connection, "SELECT id FROM lines"));
    }

    [Theory]
    [InlineData("INSERT INTO lines (id, tenant_id, code, name, color, active, created_at, updated_at) VALUES (gen_random_uuid(), @tenant, 'X1', 'X', '#000000', true, now(), now())")]
    [InlineData("INSERT INTO tenants (id, name, slug, status, created_at, updated_at) VALUES (gen_random_uuid(), 'X', 'x-public', 'Active', now(), now())")]
    [InlineData("UPDATE routes SET version = 99 WHERE line_id = @line")]
    [InlineData("UPDATE lines SET name = 'Cambiada' WHERE id = @line")]
    [InlineData("UPDATE tenants SET name = 'Cambiada' WHERE id = @tenant")]
    [InlineData("DELETE FROM route_landmarks")]
    [InlineData("DELETE FROM routes WHERE line_id = @line")]
    public async Task PublicRole_Writes_AreDenied(string sql)
    {
        var line = await database.CreateLineAsync(_ct);
        await database.InsertRouteAsync(
            line, "Outbound", "Published", 1, RouteTestData.Wkt(RouteTestData.NorthwardLine(Longitude, Latitude, 800)), _ct);
        await using var connection = await database.OpenPublicConnectionAsync(_ct);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("tenant", line.TenantId);
        command.Parameters.AddWithValue("line", line.LineId);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(_ct));

        Assert.Equal("42501", error.SqlState);
    }

    private async Task<List<Guid>> IdsAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(_ct);
        var ids = new List<Guid>();
        while (await reader.ReadAsync(_ct))
        {
            ids.Add(reader.GetGuid(0));
        }

        return ids;
    }
}
