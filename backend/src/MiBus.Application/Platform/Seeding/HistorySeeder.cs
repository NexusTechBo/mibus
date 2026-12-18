using System.Globalization;
using MiBus.Application.Common;
using MiBus.Application.Identity;
using MiBus.Application.Persistence;
using MiBus.Application.Tenancy;
using MiBus.Domain;
using MiBus.Domain.Alerts;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;
using MiBus.Domain.Routes;
using MiBus.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Platform.Seeding;

public sealed record HistorySeedResult(int Days, int BusesCreated, int DriversCreated, int ShiftsCreated, int TripsCreated, int AlertsCreated);

public sealed class HistorySeeder(
    IAppDbContext central,
    ITenantContext tenantContext,
    IPasswordHasher passwordHasher,
    TimeProvider timeProvider)
{
    public const int DefaultDays = 14;
    public const int MaxDays = 92;
    public const string Pin = "333333";

    private const int FirstTripMinutes = 6 * 60;
    private const int LastTripStartMinutes = 19 * 60;

    private static readonly HistoryBus[] ExtraBuses =
    [
        new(Guid.Parse("00000000-0000-0000-0000-00000000b031"), "31", "9031XYZ"),
        new(Guid.Parse("00000000-0000-0000-0000-00000000b032"), "32", "9032XYZ"),
        new(Guid.Parse("00000000-0000-0000-0000-00000000b033"), "33", "9033XYZ"),
        new(Guid.Parse("00000000-0000-0000-0000-00000000b034"), "34", "9034XYZ"),
    ];

    private static readonly (string FullName, string Ci)[] ExtraDrivers =
    [
        ("Julio Torrez Cáceres", "7000031"),
        ("Marcelo Gutiérrez Mendoza", "7000032"),
        ("Wilfredo Condori Apaza", "7000033"),
        ("Fabiola Rocha Salazar", "7000034"),
    ];

    private static readonly Guid[] HistoryBusIds =
        [DevelopmentSeeder.Bus12Id, DevelopmentSeeder.Bus27Id, .. ExtraBuses.Select(b => b.Id)];

    private static readonly string[] HistoryDriverCis =
        [.. DevelopmentSeeder.Drivers.Select(d => d.Ci), .. ExtraDrivers.Select(d => d.Ci)];

    public static Guid ShiftId(DateOnly date, int busIndex) =>
        Guid.Parse(string.Create(CultureInfo.InvariantCulture, $"00000000-0000-0000-5eed-{date.DayNumber:x8}{busIndex:x4}"));

    public async Task<HistorySeedResult> RunAsync(int days, CancellationToken cancellationToken)
    {
        if (days is < 1 or > MaxDays)
        {
            throw new ArgumentOutOfRangeException(nameof(days), days, $"La cantidad de días debe estar entre 1 y {MaxDays}.");
        }

        if (tenantContext.TenantId != DevelopmentSeeder.TenantId)
        {
            throw new InvalidOperationException($"El historial debe ejecutarse con la central {DevelopmentSeeder.TenantId} como tenant actual.");
        }

        if (!await central.Lines.AnyAsync(l => l.Id == DevelopmentSeeder.LineId, cancellationToken))
        {
            throw new InvalidOperationException("Falta la línea 105 de la central de prueba: ejecute primero el comando seed.");
        }

        var routes = await central.Routes.AsNoTracking()
            .Include(r => r.Landmarks)
            .Where(r => r.LineId == DevelopmentSeeder.LineId && r.Status == RouteStatus.Published)
            .ToDictionaryAsync(r => r.Direction, cancellationToken);
        if (!routes.ContainsKey(Direction.Outbound) || !routes.ContainsKey(Direction.Inbound))
        {
            throw new InvalidOperationException("La línea 105 necesita sus rutas de ida y vuelta publicadas: ejecute primero el comando seed.");
        }

        var (busesCreated, driversCreated) = await EnsureFleetAsync(cancellationToken);
        var buses = await central.Buses.AsNoTracking()
            .Where(b => HistoryBusIds.Contains(b.Id))
            .OrderBy(b => b.Id)
            .Select(b => b.Id)
            .ToListAsync(cancellationToken);
        var drivers = await central.Drivers.AsNoTracking()
            .Where(d => HistoryDriverCis.Contains(d.Ci))
            .OrderBy(d => d.Ci)
            .Select(d => d.Id)
            .ToListAsync(cancellationToken);
        if (buses.Count != HistoryBusIds.Length || drivers.Count != HistoryDriverCis.Length)
        {
            throw new InvalidOperationException("Faltan buses o choferes de la central de prueba: ejecute primero el comando seed.");
        }

        var acknowledgedBy = await central.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.TenantOperator)
            .OrderBy(u => u.Id)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var today = BoliviaTime.Today(timeProvider);
        var shifts = 0;
        var trips = 0;
        var alerts = 0;
        for (var offset = days; offset >= 1; offset--)
        {
            var date = today.AddDays(-offset);
            for (var busIndex = 0; busIndex < buses.Count; busIndex++)
            {
                var shiftId = ShiftId(date, busIndex);
                if (await central.Shifts.AnyAsync(s => s.Id == shiftId, cancellationToken))
                {
                    continue;
                }

                var driverId = drivers[(busIndex + date.DayNumber) % drivers.Count];
                var (newTrips, newAlerts) = await SeedShiftAsync(
                    new HistoryShift(shiftId, date, busIndex, buses[busIndex], driverId),
                    routes,
                    acknowledgedBy,
                    cancellationToken);
                shifts++;
                trips += newTrips;
                alerts += newAlerts;
            }
        }

        return new HistorySeedResult(days, busesCreated, driversCreated, shifts, trips, alerts);
    }

    private async Task<(int Buses, int Drivers)> EnsureFleetAsync(CancellationToken cancellationToken)
    {
        var busIds = ExtraBuses.Select(b => b.Id).ToList();
        var existingBuses = (await central.Buses.AsNoTracking()
                .Where(b => busIds.Contains(b.Id))
                .Select(b => b.Id)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        var cis = ExtraDrivers.Select(d => d.Ci).ToList();
        var existingCis = (await central.Drivers.AsNoTracking()
                .Where(d => cis.Contains(d.Ci))
                .Select(d => d.Ci)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

        var buses = 0;
        foreach (var bus in ExtraBuses.Where(b => !existingBuses.Contains(b.Id)))
        {
            var created = Bus.Create(DevelopmentSeeder.LineId, null, bus.Plate, bus.InternalNumber, VehicleType.Micro, 30);
            central.Entry(created).Property(b => b.Id).CurrentValue = bus.Id;
            central.Buses.Add(created);
            buses++;
        }

        var drivers = 0;
        string? pinHash = null;
        foreach (var (fullName, ci) in ExtraDrivers.Where(d => !existingCis.Contains(d.Ci)))
        {
            pinHash ??= passwordHasher.Hash(Pin);
            central.Drivers.Add(Driver.Create(fullName, ci, "7" + ci, "LIC-" + ci, "C", new DateOnly(2028, 12, 31), pinHash));
            drivers++;
        }

        if (buses + drivers > 0)
        {
            await central.SaveChangesAsync(cancellationToken);
        }

        return (buses, drivers);
    }

    private async Task<(int Trips, int Alerts)> SeedShiftAsync(
        HistoryShift plan,
        IReadOnlyDictionary<Direction, Route> routes,
        Guid? acknowledgedBy,
        CancellationToken cancellationToken)
    {
        var seed = (plan.Date.DayNumber * 31) + plan.BusIndex;
        var startMinutes = FirstTripMinutes + (plan.BusIndex * 9) + Jitter(seed, 6);
        var direction = plan.BusIndex % 2 == 0 ? Direction.Outbound : Direction.Inbound;
        var startedAt = BoliviaTime.At(plan.Date, TimeOnly.MinValue).AddMinutes(startMinutes);
        var shift = Shift.Start(DevelopmentSeeder.LineId, plan.BusId, plan.DriverId, direction, routes[direction].Id, startedAt);
        central.Entry(shift).Property(s => s.Id).CurrentValue = plan.ShiftId;

        var measurements = new List<TripMeasurement>();
        var cursor = startedAt;
        var lastStart = BoliviaTime.At(plan.Date, TimeOnly.MinValue).AddMinutes(LastTripStartMinutes);
        var sequence = 0;
        while (true)
        {
            var route = routes[direction];
            var tripSeed = seed + (sequence * 7);
            var incomplete = Jitter(tripSeed, 12) == 0;
            var minutes = 48 + Jitter(tripSeed + 1, 18);
            var covered = incomplete ? route.LengthM * (40 + Jitter(tripSeed + 2, 30)) / 100 : route.LengthM - Jitter(tripSeed + 3, 60);
            var distance = incomplete ? covered + Jitter(tripSeed + 4, 400) : route.LengthM + 40 + Jitter(tripSeed + 4, 160);
            var midCrossedAt = covered >= TripCompletion.MidpointM(route.LengthM)
                ? cursor.AddMinutes((minutes / 2.0) + Jitter(tripSeed + 5, 5) - 2)
                : (DateTimeOffset?)null;
            measurements.Add(new TripMeasurement(distance, covered, midCrossedAt));
            cursor = cursor.AddMinutes(minutes);
            sequence++;
            var next = direction == Direction.Outbound ? Direction.Inbound : Direction.Outbound;
            var layover = 4 + Jitter(tripSeed + 6, 8);
            if (cursor.AddMinutes(layover) > lastStart)
            {
                break;
            }

            cursor = cursor.AddMinutes(layover);
            shift.SwitchDirection(next, routes[next].Id, cursor);
            direction = next;
        }

        shift.End(cursor);
        foreach (var (trip, measurement) in shift.Trips.OrderBy(t => t.Sequence).Zip(measurements))
        {
            trip.RecordMeasurement(measurement, routes[trip.Direction].LengthM, TripCompletion.DefaultRatio, trip.EndedAt!.Value.AddMinutes(35));
        }

        await using var transaction = await central.Database.BeginTransactionAsync(cancellationToken);
        central.Shifts.Add(shift);
        await central.SaveChangesAsync(cancellationToken);
        var alerts = await SeedAlertsAsync(shift, seed, routes, acknowledgedBy, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (shift.Trips.Count, alerts);
    }

    private async Task<int> SeedAlertsAsync(
        Shift shift,
        int seed,
        IReadOnlyDictionary<Direction, Route> routes,
        Guid? acknowledgedBy,
        CancellationToken cancellationToken)
    {
        var plans = new List<(AlertType Type, Trip Trip, int StartMinute, int DurationMinutes)>();
        var trips = shift.Trips.OrderBy(t => t.Sequence).ToList();
        if (seed % 5 == 0 && trips.Count > 3)
        {
            plans.Add((AlertType.OffRoute, trips[2], 15, 6 + Jitter(seed, 6)));
        }

        if (seed % 7 == 0 && trips.Count > 5)
        {
            plans.Add((AlertType.Stopped, trips[4], 20, 12 + Jitter(seed + 1, 10)));
        }

        if (seed % 9 == 0 && trips.Count > 7)
        {
            plans.Add((AlertType.NoSignal, trips[6], 30, 3 + Jitter(seed + 2, 4)));
        }

        var created = new List<(Alert Alert, DateTimeOffset ClosedAt)>();
        foreach (var (type, trip, startMinute, durationMinutes) in plans)
        {
            var route = routes[trip.Direction];
            var landmark = route.Landmarks.OrderBy(l => Math.Abs(l.ProgressM - (route.LengthM / 2))).FirstOrDefault();
            var startedAt = trip.StartedAt.AddMinutes(startMinute);
            var openedAt = startedAt.AddMinutes(type switch
            {
                AlertType.OffRoute => AlertThresholds.Default.OffRouteMinutes,
                AlertType.Stopped => AlertThresholds.Default.StoppedMinutes,
                _ => AlertThresholds.Default.NoSignalMinutes,
            });
            var alert = Alert.Open(
                new AlertOpening(
                    type,
                    shift.LineId,
                    shift.BusId,
                    shift.DriverId,
                    shift.Id,
                    type == AlertType.NoSignal ? null : trip.Id,
                    trip.Direction,
                    startedAt,
                    PeakOffRouteM: type == AlertType.OffRoute ? 450 + Jitter(seed + 3, 500) : null,
                    StoppedProgressM: type == AlertType.Stopped ? route.LengthM / 2 : null,
                    LandmarkName: landmark?.Name,
                    Lat: landmark?.Geometry.Y,
                    Lng: landmark?.Geometry.X),
                openedAt);
            central.Alerts.Add(alert);
            created.Add((alert, openedAt.AddMinutes(durationMinutes)));
        }

        if (created.Count == 0)
        {
            return 0;
        }

        await central.SaveChangesAsync(cancellationToken);
        foreach (var (alert, closedAt) in created)
        {
            DateTimeOffset? closed = closedAt;
            AlertCloseReason? reason = AlertCloseReason.Resolved;
            var acknowledge = acknowledgedBy is not null && alert.Type != AlertType.NoSignal;
            DateTimeOffset? acknowledgedAt = acknowledge ? alert.OpenedAt.AddMinutes(2) : null;
            var acknowledgedUser = acknowledge ? acknowledgedBy : null;
            var note = acknowledge ? "Se llamó al chofer (historial de prueba)." : null;
            await central.Alerts
                .Where(a => a.Id == alert.Id)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(a => a.ClosedAt, closed)
                        .SetProperty(a => a.CloseReason, reason)
                        .SetProperty(a => a.AcknowledgedByUserId, acknowledgedUser)
                        .SetProperty(a => a.AcknowledgedAt, acknowledgedAt)
                        .SetProperty(a => a.Note, note),
                    cancellationToken);
        }

        return created.Count;
    }

    private static int Jitter(int seed, int range)
    {
        var mixed = unchecked((uint)seed * 2654435761u);
        mixed ^= mixed >> 16;
        return (int)(mixed % (uint)range);
    }

    private sealed record HistoryBus(Guid Id, string InternalNumber, string Plate);

    private sealed record HistoryShift(Guid ShiftId, DateOnly Date, int BusIndex, Guid BusId, Guid DriverId);
}
