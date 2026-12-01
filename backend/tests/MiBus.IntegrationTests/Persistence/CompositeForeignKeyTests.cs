using MiBus.Domain.Fleet;
using MiBus.IntegrationTests.Database;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class CompositeForeignKeyTests(PostgresFixture database)
{
    private const string ForeignKeyViolation = "23503";

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task RawInsert_BusReferencingAnotherTenantsLineOrOwner_FailsInTheDatabase(bool foreignLine, bool foreignOwner)
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        await using var connection = await database.OpenAppConnectionAsync(a.TenantId, _ct);
        await using var command = new NpgsqlCommand("""
            INSERT INTO buses (id, tenant_id, line_id, owner_id, plate, internal_number, vehicle_type, capacity, status, created_at, updated_at)
            VALUES (@id, @tenant, @line, @owner, @plate, '77', 'Micro', 30, 'Active', now(), now())
            """, connection);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("tenant", a.TenantId);
        command.Parameters.AddWithValue("line", foreignLine ? b.LineId : a.LineId);
        command.Parameters.AddWithValue("owner", foreignOwner ? b.OwnerId : a.OwnerId);
        command.Parameters.AddWithValue("plate", "X" + TestData.Unique());

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(_ct));

        Assert.Equal(ForeignKeyViolation, error.SqlState);
    }

    [Fact]
    public async Task EfInsert_BusWithAnotherTenantsLine_FailsInTheDatabase()
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        await using var services = database.CreateServices();
        await using var scope = services.CreateTenantScope(a.TenantId);
        var db = scope.AppDb();
        db.Buses.Add(Bus.Create(b.LineId, null, "X" + TestData.Unique(), "1", VehicleType.Minibus, 20));

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(_ct));

        Assert.Equal(ForeignKeyViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
    }
}
