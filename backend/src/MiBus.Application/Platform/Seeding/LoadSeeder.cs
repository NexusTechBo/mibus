using System.Globalization;
using MiBus.Application.Auditing;
using MiBus.Application.Identity;
using MiBus.Application.Persistence;
using MiBus.Application.Routes;
using MiBus.Application.Tenancy;
using MiBus.Domain.Fleet;
using MiBus.Domain.Routes;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Platform.Seeding;

public sealed record LoadSeedResult(bool TenantCreated, int Lines, int LinesCreated, int Buses, int BusesCreated, int DriversCreated);

public sealed class LoadSeeder(
    IPlatformDbContext platform,
    IAppDbContext central,
    ITenantContext tenantContext,
    IPasswordHasher passwordHasher,
    RoutePlanner routePlanner,
    TimeProvider timeProvider)
{
    public static readonly Guid TenantId = Guid.Parse("00000000-0000-0000-0000-00000000ca00");

    public const string TenantName = "Central de carga";
    public const string TenantSlug = "central-carga";
    public const string Pin = "123456";
    public const int MaxBuses = 2000;
    public const int BusesPerLine = 100;

    public static Guid LineId(int line) => Guid.Parse(string.Create(CultureInfo.InvariantCulture, $"00000000-0000-0000-00ca-{line:x12}"));

    public static string Ci(int index) => string.Create(CultureInfo.InvariantCulture, $"8{index:000000}");

    public async Task<LoadSeedResult> RunAsync(int buses, CancellationToken cancellationToken)
    {
        if (buses is < 1 or > MaxBuses)
        {
            throw new ArgumentOutOfRangeException(nameof(buses), buses, $"La cantidad de buses debe estar entre 1 y {MaxBuses}.");
        }

        if (tenantContext.TenantId != TenantId)
        {
            throw new InvalidOperationException($"El seed de carga debe ejecutarse con la central {TenantId} como tenant actual.");
        }

        var tenantCreated = await EnsureTenantAsync(cancellationToken);
        var routes = DevelopmentSeeder.RouteResources
            .Select(SeedRouteFile.Load)
            .Select(seed => (seed.Direction, Plan: routePlanner.Plan(seed.Geometry, seed.Landmarks)))
            .ToList();
        var pinHash = passwordHasher.Hash(Pin);
        var lines = (buses + BusesPerLine - 1) / BusesPerLine;
        var linesCreated = 0;
        var busesCreated = 0;
        var driversCreated = 0;
        for (var line = 1; line <= lines; line++)
        {
            if (await EnsureLineAsync(line, routes, cancellationToken))
            {
                linesCreated++;
            }

            var count = Math.Min(BusesPerLine, buses - ((line - 1) * BusesPerLine));
            var (newBuses, newDrivers) = await EnsureFleetAsync(line, count, pinHash, cancellationToken);
            busesCreated += newBuses;
            driversCreated += newDrivers;
        }

        return new LoadSeedResult(tenantCreated, lines, linesCreated, buses, busesCreated, driversCreated);
    }

    private async Task<bool> EnsureTenantAsync(CancellationToken cancellationToken)
    {
        if (await platform.Tenants.AnyAsync(t => t.Id == TenantId, cancellationToken))
        {
            return false;
        }

        var tenant = Tenant.Create(TenantName, TenantSlug);
        platform.Entry(tenant).Property(t => t.Id).CurrentValue = TenantId;
        platform.Tenants.Add(tenant);
        await platform.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<bool> EnsureLineAsync(
        int number,
        IReadOnlyList<(Domain.Direction Direction, RoutePlan Plan)> routes,
        CancellationToken cancellationToken)
    {
        var lineId = LineId(number);
        if (await central.Lines.AnyAsync(l => l.Id == lineId, cancellationToken))
        {
            return false;
        }

        await using var transaction = await central.Database.BeginTransactionAsync(cancellationToken);
        var code = string.Create(CultureInfo.InvariantCulture, $"C{number:00}");
        var line = Line.Create(code, $"Carga {code}", "#6D4C41");
        central.Entry(line).Property(l => l.Id).CurrentValue = lineId;
        central.Lines.Add(line);
        await central.SaveChangesAsync(cancellationToken);

        foreach (var (direction, plan) in routes)
        {
            var route = Route.CreateDraft(lineId, direction, 1, plan.Path, plan.Landmarks);
            central.Routes.Add(route);
            await central.SaveChangesAsync(cancellationToken);
            route.Publish(publishedBy: null, timeProvider.GetUtcNow());
            central.AuditLogs.Add(AuditTrail.BySystem(AuditActions.RoutePublished, AuditEntities.Route, route.Id, RouteService.Snapshot(route)));
            await central.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<(int Buses, int Drivers)> EnsureFleetAsync(int line, int count, string pinHash, CancellationToken cancellationToken)
    {
        var lineId = LineId(line);
        var numbers = await central.Buses.AsNoTracking()
            .Where(b => b.LineId == lineId)
            .Select(b => b.InternalNumber)
            .ToListAsync(cancellationToken);
        var existingNumbers = numbers.ToHashSet(StringComparer.Ordinal);
        var cis = Enumerable.Range(1, count).Select(i => Ci(((line - 1) * BusesPerLine) + i)).ToList();
        var existingCis = (await central.Drivers.AsNoTracking()
                .Where(d => cis.Contains(d.Ci))
                .Select(d => d.Ci)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

        var buses = 0;
        var drivers = 0;
        var expiresOn = new DateOnly(2030, 12, 31);
        for (var i = 1; i <= count; i++)
        {
            var number = i.ToString("000", CultureInfo.InvariantCulture);
            if (!existingNumbers.Contains(number))
            {
                var plate = string.Create(CultureInfo.InvariantCulture, $"CA{line:00}{number}");
                central.Buses.Add(Bus.Create(lineId, null, plate, number, VehicleType.Micro, 30));
                buses++;
            }

            var ci = cis[i - 1];
            if (!existingCis.Contains(ci))
            {
                central.Drivers.Add(Driver.Create(
                    string.Create(CultureInfo.InvariantCulture, $"Chofer de carga {ci}"),
                    ci,
                    "7" + ci,
                    "LIC-" + ci,
                    "C",
                    expiresOn,
                    pinHash));
                drivers++;
            }
        }

        if (buses + drivers > 0)
        {
            await central.SaveChangesAsync(cancellationToken);
        }

        return (buses, drivers);
    }
}

public sealed class LoadFleetDirectory(IAppDbContext db)
{
    public async Task<IReadOnlyList<Guid>> ActiveBusesInOrderAsync(CancellationToken cancellationToken) =>
        await (
                from bus in db.Buses.AsNoTracking()
                join line in db.Lines on bus.LineId equals line.Id
                where bus.Status == BusStatus.Active && line.Active
                orderby line.Code, bus.InternalNumber, bus.Id
                select bus.Id)
            .ToListAsync(cancellationToken);
}
