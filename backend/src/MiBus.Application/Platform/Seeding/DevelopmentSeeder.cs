using System.Text;
using MiBus.Application.Alerts;
using MiBus.Application.Auditing;
using MiBus.Application.Fares;
using MiBus.Application.Identity;
using MiBus.Application.Persistence;
using MiBus.Application.Platform.Bootstrap;
using MiBus.Application.Routes;
using MiBus.Application.Tenancy;
using MiBus.Application.Zones;
using MiBus.Domain.Alerts;
using MiBus.Domain.Fares;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;
using MiBus.Domain.Routes;
using MiBus.Domain.Tenancy;
using MiBus.Domain.Zones;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Platform.Seeding;

public sealed record SeedUserCredentials(string Email, string Password, UserRole Role, string? TotpSecret);

public sealed record SeedDriverCredentials(string FullName, string Ci, string Pin);

public sealed record DevelopmentSeedResult(
    bool TenantCreated,
    bool PlatformAdminCreated,
    bool FleetCreated,
    bool RoutesCreated,
    bool ZonesCreated,
    bool FaresCreated,
    bool AlertSettingsCreated,
    IReadOnlyList<FareWarning> FareWarnings,
    IReadOnlyList<SeedUserCredentials> Users,
    IReadOnlyList<SeedDriverCredentials> Drivers);

public sealed class DevelopmentSeeder(
    IPlatformDbContext platform,
    IAppDbContext central,
    PlatformAdminBootstrapper platformAdmins,
    ITenantContext tenantContext,
    IPasswordHasher passwordHasher,
    ITotpService totp,
    ITotpSecretProtector totpProtector,
    RoutePlanner routePlanner,
    ZonePlanner zonePlanner,
    TimeProvider timeProvider)
{
    public static readonly Guid TenantId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public static readonly Guid LineId = Guid.Parse("00000000-0000-0000-0000-000000000105");
    public static readonly Guid Bus12Id = Guid.Parse("00000000-0000-0000-0000-00000000b001");
    public static readonly Guid Bus27Id = Guid.Parse("00000000-0000-0000-0000-00000000b002");
    public static readonly Guid CercadoZoneId = Guid.Parse("00000000-0000-0000-0000-0000000a0001");
    public static readonly Guid QuillacolloZoneId = Guid.Parse("00000000-0000-0000-0000-0000000a0002");

    public const string ZonesResource = "MiBus.Seeding.zonas-desarrollo.geojson";

    public const string TenantName = "Central de prueba";
    public const string TenantSlug = "central-prueba";
    public const string Password = "mibus-dev-2026";
    public const string PlatformAdminEmail = "plataforma@mibus.dev";
    public const string TenantAdminEmail = "admin@central-prueba.dev";
    public const string TenantOperatorEmail = "operador@central-prueba.dev";

    public static readonly string[] RouteResources = ["MiBus.Seeding.linea-105-ida.geojson", "MiBus.Seeding.linea-105-vuelta.geojson"];

    private static readonly byte[] TotpSecret = Encoding.ASCII.GetBytes("MiBus-dev-TOTP-2026!");

    public static IReadOnlyList<SeedDriverCredentials> Drivers => DriverCredentials;

    private static readonly SeedDriverCredentials[] DriverCredentials =
    [
        new("Carlos Mamani Quispe", "7000001", "111111"),
        new("Roberto Choque Flores", "7000002", "222222"),
    ];

    public async Task<DevelopmentSeedResult> RunAsync(CancellationToken cancellationToken)
    {
        if (tenantContext.TenantId != TenantId)
        {
            throw new InvalidOperationException($"El seed debe ejecutarse con la central {TenantId} como tenant actual.");
        }

        var platformAdmin = await platformAdmins.EnsureWithKnownCredentialsAsync(
            PlatformAdminEmail,
            "Administración MiBus",
            Password,
            TotpSecret,
            cancellationToken);
        var tenantCreated = await SeedTenantAndUsersAsync(cancellationToken);
        var fleetCreated = await SeedFleetAsync(cancellationToken);
        var routesCreated = await SeedRoutesAsync(cancellationToken);
        var zonesCreated = await SeedZonesAsync(cancellationToken);
        var (faresCreated, fareWarnings) = await SeedFaresAsync(cancellationToken);
        var alertSettingsCreated = await SeedAlertSettingsAsync(cancellationToken);
        var secret = totp.ToBase32(TotpSecret);
        return new DevelopmentSeedResult(
            tenantCreated,
            platformAdmin.Status == PlatformAdminBootstrapStatus.Created,
            fleetCreated,
            routesCreated,
            zonesCreated,
            faresCreated,
            alertSettingsCreated,
            fareWarnings,
            [
                new(PlatformAdminEmail, Password, UserRole.PlatformAdmin, secret),
                new(TenantAdminEmail, Password, UserRole.TenantAdmin, secret),
                new(TenantOperatorEmail, Password, UserRole.TenantOperator, null),
            ],
            DriverCredentials);
    }

    private async Task<bool> SeedTenantAndUsersAsync(CancellationToken cancellationToken)
    {
        if (await platform.Tenants.AnyAsync(t => t.Id == TenantId, cancellationToken))
        {
            return false;
        }

        var tenant = Tenant.Create(TenantName, TenantSlug);
        platform.Entry(tenant).Property(t => t.Id).CurrentValue = TenantId;
        platform.Tenants.Add(tenant);

        var hash = passwordHasher.Hash(Password);
        AddUser(User.CreateTenantUser(TenantAdminEmail, "Ana Rojas", UserRole.TenantAdmin, hash, TenantId), withTotp: true);
        AddUser(User.CreateTenantUser(TenantOperatorEmail, "Oscar Vargas", UserRole.TenantOperator, hash, TenantId), withTotp: false);
        await platform.SaveChangesAsync(cancellationToken);
        return true;
    }

    private void AddUser(User user, bool withTotp)
    {
        user.SetPassword(user.PasswordHash, mustChangePassword: false);
        if (withTotp)
        {
            user.StartTotpEnrollment(totpProtector.Protect(TotpSecret, user.Id));
            user.CompleteTotpEnrollment(acceptedStep: 0, timeProvider.GetUtcNow());
        }

        platform.Users.Add(user);
    }

    private async Task<bool> SeedFleetAsync(CancellationToken cancellationToken)
    {
        if (await central.Lines.AnyAsync(l => l.Id == LineId, cancellationToken))
        {
            return false;
        }

        var line = Line.Create("105", "Cala Cala – La Cancha", "#0E6B55");
        central.Entry(line).Property(l => l.Id).CurrentValue = LineId;
        central.Lines.Add(line);

        var juan = Owner.Create("Juan Pérez Rojas", "4567890", "70711111");
        var maria = Owner.Create("María Fernández Vargas", "5678901", "70722222");
        central.Owners.AddRange(juan, maria);

        AddBus(Bus12Id, juan.Id, "9001XYZ", "12");
        AddBus(Bus27Id, maria.Id, "9002XYZ", "27");

        var expiresOn = new DateOnly(2028, 12, 31);
        foreach (var credentials in DriverCredentials)
        {
            central.Drivers.Add(Driver.Create(
                credentials.FullName,
                credentials.Ci,
                "7" + credentials.Ci,
                "LIC-" + credentials.Ci,
                "C",
                expiresOn,
                passwordHasher.Hash(credentials.Pin)));
        }

        await central.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<bool> SeedRoutesAsync(CancellationToken cancellationToken)
    {
        if (await central.Routes.AnyAsync(r => r.LineId == LineId, cancellationToken))
        {
            return false;
        }

        await using var transaction = await central.Database.BeginTransactionAsync(cancellationToken);
        foreach (var resource in RouteResources)
        {
            var seed = SeedRouteFile.Load(resource);
            var plan = routePlanner.Plan(seed.Geometry, seed.Landmarks);
            var route = Route.CreateDraft(LineId, seed.Direction, 1, plan.Path, plan.Landmarks);
            central.Routes.Add(route);
            await central.SaveChangesAsync(cancellationToken);

            route.Publish(publishedBy: null, timeProvider.GetUtcNow());
            central.AuditLogs.Add(AuditTrail.BySystem(AuditActions.RoutePublished, AuditEntities.Route, route.Id, RouteService.Snapshot(route)));
            await central.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<bool> SeedZonesAsync(CancellationToken cancellationToken)
    {
        var created = false;
        foreach (var seed in SeedZoneFile.Load(ZonesResource))
        {
            if (await central.Zones.AnyAsync(z => z.Id == seed.Id, cancellationToken))
            {
                continue;
            }

            var shape = zonePlanner.Plan(seed.Geometry);
            var zone = Zone.Create(seed.Name, shape.Geometry);
            central.Entry(zone).Property(z => z.Id).CurrentValue = seed.Id;
            central.Zones.Add(zone);
            central.AuditLogs.Add(AuditTrail.BySystem(
                AuditActions.ZoneCreated,
                AuditEntities.Zone,
                seed.Id,
                ZoneService.Snapshot(zone, shape.AreaM2)));
            await central.SaveChangesAsync(cancellationToken);
            created = true;
        }

        return created;
    }

    private async Task<(bool Created, IReadOnlyList<FareWarning> Warnings)> SeedFaresAsync(CancellationToken cancellationToken)
    {
        if (await central.FareTables.AnyAsync(t => t.LineId == LineId, cancellationToken))
        {
            return (false, []);
        }

        var zones = await central.Zones.AsNoTracking()
            .Where(z => (z.Id == CercadoZoneId || z.Id == QuillacolloZoneId) && z.Status == ZoneStatus.Active)
            .Select(z => new FareZone(z.Id, z.Name, z.Geometry))
            .ToListAsync(cancellationToken);
        if (zones.Count != 2)
        {
            throw new InvalidOperationException("Faltan las zonas de desarrollo Cochabamba (Cercado) y Quillacollo para la tarifa de la 105.");
        }

        var now = timeProvider.GetUtcNow();
        await using var transaction = await central.Database.BeginTransactionAsync(cancellationToken);
        var table = FareTable.CreateDraft(LineId, 1);
        table.Replace(
            effectiveFrom: null,
            [
                new FareCategorySetting(PassengerCategory.General, FareCalculation.FixedAmount),
                new FareCategorySetting(PassengerCategory.Student, FareCalculation.DiscountPercent, 50),
                new FareCategorySetting(PassengerCategory.Senior, FareCalculation.FixedAmount),
            ],
            [
                new FareAmount(FareSegment.Between(CercadoZoneId, CercadoZoneId), PassengerCategory.General, 300),
                new FareAmount(FareSegment.Between(CercadoZoneId, QuillacolloZoneId), PassengerCategory.General, 450),
            ]);
        central.FareTables.Add(table);
        await central.SaveChangesAsync(cancellationToken);

        table.PrepareForPublication(zones.ToDictionary(z => z.Id, z => z.Name), now);
        await central.SaveChangesAsync(cancellationToken);
        table.Publish(publishedBy: null, now);
        central.AuditLogs.Add(AuditTrail.BySystem(
            AuditActions.FareTablePublished,
            AuditEntities.FareTable,
            table.Id,
            FareService.PublicationSnapshot(table, previousVersion: null, FareService.GeneralChanges([], [.. table.Rules]))));
        await central.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return (true, await FareQueries.WarningsAsync(central, LineId, zones, cancellationToken));
    }

    private async Task<bool> SeedAlertSettingsAsync(CancellationToken cancellationToken)
    {
        if (await central.AlertSettings.AnyAsync(cancellationToken))
        {
            return false;
        }

        var settings = AlertSettings.Create(AlertThresholds.Default);
        central.AlertSettings.Add(settings);
        central.AuditLogs.Add(AuditTrail.BySystem(
            AuditActions.AlertSettingsUpdated,
            AuditEntities.AlertSettings,
            settings.Id,
            AlertSettingsService.Snapshot(settings.Thresholds)));
        await central.SaveChangesAsync(cancellationToken);
        return true;
    }

    private void AddBus(Guid id, Guid ownerId, string plate, string internalNumber)
    {
        var bus = Bus.Create(LineId, ownerId, plate, internalNumber, VehicleType.Micro, 30);
        central.Entry(bus).Property(b => b.Id).CurrentValue = id;
        central.Buses.Add(bus);
    }
}
