using System.ComponentModel;
using System.Text.RegularExpressions;
using FluentValidation;
using MiBus.Application.Geography;
using MiBus.Application.Persistence;
using MiBus.Application.Tracking.History;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace MiBus.Application.Shifts;

public sealed record ShiftTrackQuery(
    Guid? TripId = null,
    DateTimeOffset? Since = null,
    double? SimplifyM = null,
    string? SinceText = null);

[Description(
    "Rastro grabado de un turno o de una de sus vueltas, leído del historial de posiciones (90 días). from y to son la ventana " +
    "consultada: el turno o la vuelta con 1 min de margen, desde since si se envió, hasta el cierre o ahora; si since es " +
    "posterior al fin de la ventana, from = to = fin de la ventana y no hay posiciones. pointCount cuenta " +
    "las posiciones crudas; geometry es la línea simplificada (como máximo 5000 vértices, con 6 decimales) y es null si no hay " +
    "al menos dos posiciones distintas.")]
public sealed record ShiftTrackResponse(
    Guid ShiftId,
    Guid? TripId,
    DateTimeOffset From,
    DateTimeOffset To,
    int PointCount,
    LineStringGeometry? Geometry);

public sealed partial class ShiftTrackQueryValidator : AbstractValidator<ShiftTrackQuery>
{
    public ShiftTrackQueryValidator()
    {
        RuleFor(q => q.SinceText)
            .Must(text => text is null || OffsetDateTime().IsMatch(text.Trim()))
            .OverridePropertyName("since")
            .WithMessage("La fecha since debe incluir la zona horaria (por ejemplo 2026-12-15T08:00:00-04:00 o 2026-12-15T12:00:00Z).");
        RuleFor(q => q.SimplifyM)
            .InclusiveBetween(0, ShiftTrackService.MaxSimplifyM)
            .WithMessage($"La tolerancia de simplificación (simplifyM) debe estar entre 0 y {ShiftTrackService.MaxSimplifyM:0} metros.");
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}(:\d{2}(\.\d+)?)?(Z|[+-]\d{2}(:?\d{2})?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OffsetDateTime();
}

public sealed class ShiftTrackService(
    IAppDbContext db,
    IPositionHistory history,
    IValidator<ShiftTrackQuery> validator,
    TimeProvider timeProvider)
{
    public const double DefaultSimplifyM = 5;
    public const double MaxSimplifyM = 50;
    public const int MaxVertices = 5000;
    public const int CoordinateDecimals = 6;
    public static readonly TimeSpan WindowMargin = TimeSpan.FromMinutes(1);

    public async Task<ShiftTrackResponse?> GetAsync(Guid shiftId, ShiftTrackQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await validator.ValidateAndThrowAsync(query, cancellationToken);
        var span = query.TripId is { } tripId
            ? await db.Trips.AsNoTracking()
                .Where(t => t.Id == tripId && t.ShiftId == shiftId)
                .Select(t => new TrackSpan(t.StartedAt, t.EndedAt))
                .SingleOrDefaultAsync(cancellationToken)
            : await db.Shifts.AsNoTracking()
                .Where(s => s.Id == shiftId)
                .Select(s => new TrackSpan(s.StartedAt, s.EndedAt))
                .SingleOrDefaultAsync(cancellationToken);
        if (span is null)
        {
            return null;
        }

        var from = span.StartedAt.ToUniversalTime() - WindowMargin;
        if (query.Since is { } since && since.ToUniversalTime() > from)
        {
            from = since.ToUniversalTime();
        }

        var to = (span.EndedAt ?? timeProvider.GetUtcNow()).ToUniversalTime() + WindowMargin;
        if (from > to)
        {
            return new ShiftTrackResponse(shiftId, query.TripId, to, to, 0, null);
        }

        var track = await history.ReadTrackAsync(
            new TrackSelection(shiftId, query.TripId, from, to, query.SimplifyM ?? DefaultSimplifyM),
            cancellationToken);
        return new ShiftTrackResponse(shiftId, query.TripId, from, to, track.PointCount, ToGeometry(track.Line));
    }

    public static LineStringGeometry? ToGeometry(LineString? line)
    {
        if (line is null || line.NumPoints < 2)
        {
            return null;
        }

        return new LineStringGeometry(
            GeoJsonLineStringType.LineString,
            [.. Thin(line.Coordinates, MaxVertices).Select(c => new[] { Round(c.X), Round(c.Y) })]);
    }

    public static Coordinate[] Thin(Coordinate[] coordinates, int maxVertices)
    {
        ArgumentNullException.ThrowIfNull(coordinates);
        if (coordinates.Length <= maxVertices)
        {
            return coordinates;
        }

        var step = (coordinates.Length - 1) / (double)(maxVertices - 1);
        return [.. Enumerable.Range(0, maxVertices).Select(i => coordinates[(int)Math.Round(i * step, MidpointRounding.AwayFromZero)])];
    }

    private static double Round(double value) => Math.Round(value, CoordinateDecimals, MidpointRounding.AwayFromZero);

    private sealed record TrackSpan(DateTimeOffset StartedAt, DateTimeOffset? EndedAt);
}
