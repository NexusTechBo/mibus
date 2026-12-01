using MiBus.IntegrationTests.Database;
using Microsoft.EntityFrameworkCore;

namespace MiBus.IntegrationTests.Persistence;

public sealed class TenantQueryFilterTests(PostgresFixture database) : IAsyncDisposable
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly Microsoft.Extensions.DependencyInjection.ServiceProvider _services = database.CreateServices();

    [Fact]
    public async Task Filter_WithTenantA_ReturnsOnlyTenantA()
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        await using var scope = _services.CreateTenantScope(a.TenantId);

        var lines = await scope.AppDb().Lines.AsNoTracking().Select(l => new { l.Id, l.TenantId }).ToListAsync(_ct);
        var tenants = await scope.AppDb().Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(_ct);

        Assert.Contains(lines, l => l.Id == a.LineId);
        Assert.DoesNotContain(lines, l => l.Id == b.LineId);
        Assert.All(lines, l => Assert.Equal(a.TenantId, l.TenantId));
        Assert.Equal([a.TenantId], tenants);
    }

    [Fact]
    public async Task IgnoreQueryFilters_WithTenantA_StillReturnsOnlyTenantA()
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        await using var scope = _services.CreateTenantScope(a.TenantId);
        var db = scope.AppDb();

        var buses = await db.Buses.IgnoreQueryFilters().AsNoTracking().Select(x => new { x.Id, x.TenantId }).ToListAsync(_ct);
        var users = await db.Users.IgnoreQueryFilters().AsNoTracking().Select(x => new { x.Id, x.TenantId }).ToListAsync(_ct);
        var tenants = await db.Tenants.IgnoreQueryFilters().AsNoTracking().Select(x => x.Id).ToListAsync(_ct);

        Assert.Contains(buses, x => x.Id == a.BusId);
        Assert.DoesNotContain(buses, x => x.Id == b.BusId);
        Assert.All(buses, x => Assert.Equal(a.TenantId, x.TenantId));
        Assert.All(users, x => Assert.Equal(a.TenantId, x.TenantId));
        Assert.Equal([a.TenantId], tenants);
    }

    [Fact]
    public async Task WithoutTenant_FilterAndRlsReturnNothing()
    {
        await database.SeedTenantAsync(_ct);
        await using var scope = _services.CreateTenantScope(null);
        var db = scope.AppDb();

        Assert.Equal(0, await db.Lines.CountAsync(_ct));
        Assert.Equal(0, await db.Lines.IgnoreQueryFilters().CountAsync(_ct));
        Assert.Equal(0, await db.Drivers.IgnoreQueryFilters().CountAsync(_ct));
        Assert.Equal(0, await db.Tenants.IgnoreQueryFilters().CountAsync(_ct));
    }

    [Fact]
    public async Task NamedTenantFilter_IsAppliedToEveryTenantEntity()
    {
        await using var scope = _services.CreateTenantScope(null);
        var model = scope.AppDb().Model;

        foreach (var entityType in model.GetEntityTypes())
        {
            Assert.Contains(
                entityType.GetDeclaredQueryFilters(),
                filter => filter.Key == MiBus.Infrastructure.Persistence.MiBusDbContext.TenantFilter);
        }
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();
}
