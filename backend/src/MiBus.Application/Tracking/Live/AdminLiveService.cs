using MiBus.Application.Common;
using MiBus.Application.Persistence;
using MiBus.Application.Shifts;
using MiBus.Application.Tenancy;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Tracking.Live;

public sealed record AdminLiveBusResponse(
    Guid BusId,
    Guid LineId,
    Direction Direction,
    double Lat,
    double Lng,
    double? SpeedKmh,
    double? Heading,
    DateTimeOffset RecordedAt,
    string? InternalNumber,
    string? Plate,
    int? ProgressM,
    int? RouteLengthM,
    double? AvgSpeedKmh,
    OccupancyLevel? Occupancy,
    double? OffRouteM,
    DateTimeOffset? OccupancyReportedAt,
    DateTimeOffset? ReceivedAt,
    Guid ShiftId,
    int TripSequence,
    string LineCode,
    ShiftDriverResponse Driver);

public sealed class AdminLiveService(
    IAppDbContext db,
    ITenantContext tenantContext,
    ILiveBusStore store,
    TimeProvider timeProvider,
    LiveBusOptions options)
{
    public async Task<IReadOnlyList<AdminLiveBusResponse>> ListAsync(Guid? lineId, Direction? direction, CancellationToken cancellationToken)
    {
        RequestErrors.EnsureDefinedDirection(direction);
        if (tenantContext.TenantId is not { } tenantId)
        {
            return [];
        }

        var read = await store.GetTenantAsync(tenantId, cancellationToken);
        if (!read.IsAvailable)
        {
            throw new LiveStateUnavailableException();
        }

        var states = read.Value
            .Where(state => state.TenantId == tenantId
                && (lineId is null || state.LineId == lineId)
                && (direction is null || state.Direction == direction))
            .ToList();
        if (states.Count == 0)
        {
            return [];
        }

        var shiftIds = states.Select(state => state.ShiftId).Distinct().ToList();
        var shifts = await (
                from shift in db.Shifts.AsNoTracking()
                join driver in db.Drivers on shift.DriverId equals driver.Id
                join line in db.Lines on shift.LineId equals line.Id
                where shiftIds.Contains(shift.Id) && shift.Status == ShiftStatus.Active
                select new { shift.Id, shift.BusId, shift.LineId, LineCode = line.Code, Driver = new ShiftDriverResponse(driver.Id, driver.FullName) })
            .ToDictionaryAsync(shift => shift.Id, cancellationToken);

        var now = timeProvider.GetUtcNow();
        return [.. states
            .Where(state => shifts.TryGetValue(state.ShiftId, out var shift) && shift.BusId == state.BusId && shift.LineId == state.LineId)
            .Select(state =>
            {
                var shift = shifts[state.ShiftId];
                var moved = LiveBusMessages.ToBusMoved(state, now, options.OccupancyStaleAfter, maxOffRouteM: null);
                return new AdminLiveBusResponse(
                    moved.BusId,
                    moved.LineId,
                    moved.Direction,
                    moved.Lat,
                    moved.Lng,
                    moved.SpeedKmh,
                    moved.Heading,
                    moved.RecordedAt,
                    moved.InternalNumber,
                    moved.Plate,
                    moved.ProgressM,
                    moved.RouteLengthM,
                    moved.AvgSpeedKmh,
                    moved.Occupancy,
                    state.OffRouteM is { } offRoute ? Math.Round(offRoute, 1, MidpointRounding.AwayFromZero) : null,
                    state.OccupancyAt,
                    state.ReceivedAt,
                    state.ShiftId,
                    state.TripSequence,
                    shift.LineCode,
                    shift.Driver);
            })
            .OrderBy(bus => bus.LineCode, StringComparer.Ordinal)
            .ThenBy(bus => bus.InternalNumber, StringComparer.Ordinal)
            .ThenBy(bus => bus.BusId)];
    }
}
