using MiBus.Domain.Auditing;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;
using MiBus.IntegrationTests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.IntegrationTests.Persistence;

public sealed class SaveChangesInterceptorTests(PostgresFixture database) : IAsyncDisposable
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero));
    private ServiceProvider? _services;

    private ServiceProvider Services => _services ??= database.CreateServices(
        configure: services => services.AddSingleton<TimeProvider>(_clock));

    [Fact]
    public async Task NewEntities_GetTheCurrentTenantAndTimestamps()
    {
        var a = await database.SeedTenantAsync(_ct);
        var line = Line.Create("2b", "Línea nueva", "00aa11");
        var owner = Owner.Create("Juan  Pérez", " 1234567 lp ", null);
        var user = User.CreateTenantUser($"Op{TestData.Unique()}@Test.BO", "Operador", UserRole.TenantOperator, "hash");
        var audit = AuditLog.Record(ActorType.System, null, "seed", "lines", line.Id, """{"code":"2B"}""");

        await using (var scope = Services.CreateTenantScope(a.TenantId))
        {
            var db = scope.AppDb();
            db.Lines.Add(line);
            db.Owners.Add(owner);
            db.Buses.Add(Bus.Create(line.Id, owner.Id, "x" + TestData.Unique(), "12a", VehicleType.Trufi, 4));
            db.Users.Add(user);
            db.AuditLogs.Add(audit);
            await db.SaveChangesAsync(_ct);
        }

        Assert.Equal(a.TenantId, line.TenantId);
        Assert.Equal(a.TenantId, owner.TenantId);
        Assert.Equal(a.TenantId, user.TenantId);
        Assert.Equal(a.TenantId, audit.TenantId);
        Assert.Equal(_clock.GetUtcNow(), line.CreatedAt);
        Assert.Equal(_clock.GetUtcNow(), line.UpdatedAt);
        Assert.Equal(_clock.GetUtcNow(), audit.CreatedAt);
        Assert.Equal(a.TenantId, await database.AdminScalarAsync<Guid>("SELECT tenant_id FROM lines WHERE id = @id", line.Id, _ct));
        Assert.Equal("2B", await database.AdminScalarAsync<string>("SELECT code FROM lines WHERE id = @id", line.Id, _ct));
    }

    [Fact]
    public async Task Update_RefreshesUpdatedAtButKeepsCreatedAt()
    {
        var a = await database.SeedTenantAsync(_ct);
        var line = Line.Create("7", "Con reloj", "#123456");
        var created = _clock.GetUtcNow();
        await using (var scope = Services.CreateTenantScope(a.TenantId))
        {
            scope.AppDb().Lines.Add(line);
            await scope.AppDb().SaveChangesAsync(_ct);
        }

        _clock.Advance(TimeSpan.FromMinutes(5));
        await using (var scope = Services.CreateTenantScope(a.TenantId))
        {
            var db = scope.AppDb();
            var tracked = await db.Lines.SingleAsync(l => l.Id == line.Id, _ct);
            tracked.Deactivate();
            await db.SaveChangesAsync(_ct);
        }

        var updatedAt = await database.AdminScalarAsync<DateTime>("SELECT updated_at FROM lines WHERE id = @id", line.Id, _ct);
        var createdAt = await database.AdminScalarAsync<DateTime>("SELECT created_at FROM lines WHERE id = @id", line.Id, _ct);
        Assert.Equal(created.UtcDateTime, createdAt);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, updatedAt);
    }

    [Fact]
    public async Task NewEntity_WithAnotherTenant_Throws()
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        var line = Line.Create("900", "Ajena", "#000000");
        await using var scope = Services.CreateTenantScope(a.TenantId);
        var db = scope.AppDb();
        db.Lines.Add(line);
        db.Entry(line).Property(l => l.TenantId).CurrentValue = b.TenantId;

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(_ct));

        Assert.Equal(0L, await database.AdminScalarAsync<long>("SELECT count(*) FROM lines WHERE id = @id", line.Id, _ct));
    }

    [Fact]
    public async Task ExistingEntity_FromAnotherTenant_CannotBeModified()
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        Line foreign;
        await using (var scopeB = Services.CreateTenantScope(b.TenantId))
        {
            foreign = await scopeB.AppDb().Lines.AsNoTracking().SingleAsync(l => l.Id == b.LineId, _ct);
        }

        await using var scopeA = Services.CreateTenantScope(a.TenantId);
        var db = scopeA.AppDb();
        db.Lines.Attach(foreign);
        foreign.Deactivate();

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(_ct));
    }

    [Fact]
    public async Task Save_WithoutTenant_Throws()
    {
        await using var scope = Services.CreateTenantScope(null);
        var db = scope.AppDb();
        db.Lines.Add(Line.Create("1", "Sin tenant", "#FFFFFF"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(_ct));
    }

    [Fact]
    public async Task PlatformAdmin_CannotBeCreatedFromTheAppContext()
    {
        var a = await database.SeedTenantAsync(_ct);
        await using var scope = Services.CreateTenantScope(a.TenantId);
        var db = scope.AppDb();
        db.Users.Add(User.CreatePlatformAdmin($"root{TestData.Unique()}@test.bo", "Raíz", "hash"));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(_ct));
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    private sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
