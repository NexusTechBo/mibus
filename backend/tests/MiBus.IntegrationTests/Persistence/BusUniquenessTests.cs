using MiBus.Domain.Fleet;
using MiBus.IntegrationTests.Database;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class BusUniquenessTests(PostgresFixture database) : IAsyncDisposable
{
    private const string UniqueViolation = "23505";

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly Microsoft.Extensions.DependencyInjection.ServiceProvider _services = database.CreateServices();

    [Fact]
    public async Task ActiveBus_PlateAndInternalNumber_AreUnique()
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        var plate = await PlateOfAsync(a.BusId);

        var duplicatePlate = await Assert.ThrowsAsync<DbUpdateException>(() =>
            AddBusAsync(b.TenantId, b.LineId, plate, "99"));
        var duplicateNumber = await Assert.ThrowsAsync<DbUpdateException>(() =>
            AddBusAsync(a.TenantId, a.LineId, "N" + TestData.Unique(), "12A"));

        Assert.Equal(UniqueViolation, Assert.IsType<PostgresException>(duplicatePlate.InnerException).SqlState);
        Assert.Equal(UniqueViolation, Assert.IsType<PostgresException>(duplicateNumber.InnerException).SqlState);
    }

    [Fact]
    public async Task RetiredBus_ReleasesItsPlateAndInternalNumber()
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        var plate = await PlateOfAsync(a.BusId);

        await using (var scope = _services.CreateTenantScope(a.TenantId))
        {
            var db = scope.AppDb();
            var bus = await db.Buses.SingleAsync(x => x.Id == a.BusId, _ct);
            bus.Retire();
            await db.SaveChangesAsync(_ct);
        }

        await AddBusAsync(b.TenantId, b.LineId, plate, "1");
        await AddBusAsync(a.TenantId, a.LineId, "N" + TestData.Unique(), "12A");

        Assert.Equal(2L, await database.AdminScalarAsync<long>(
            "SELECT count(*) FROM buses WHERE plate = (SELECT plate FROM buses WHERE id = @id)", a.BusId, _ct));
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private Task<string?> PlateOfAsync(Guid busId) =>
        database.AdminScalarAsync<string>("SELECT plate FROM buses WHERE id = @id", busId, _ct);

    private async Task AddBusAsync(Guid tenantId, Guid lineId, string? plate, string internalNumber)
    {
        await using var scope = _services.CreateTenantScope(tenantId);
        var db = scope.AppDb();
        db.Buses.Add(Bus.Create(lineId, null, plate!, internalNumber, VehicleType.Micro, 30));
        await db.SaveChangesAsync(_ct);
    }
}
