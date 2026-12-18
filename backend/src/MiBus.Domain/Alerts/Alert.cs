using MiBus.Domain.Common;
using MiBus.Domain.Routes;
using NetTopologySuite.Geometries;

namespace MiBus.Domain.Alerts;

public sealed record AlertOpening(
    AlertType Type,
    Guid LineId,
    Guid BusId,
    Guid DriverId,
    Guid ShiftId,
    Guid? TripId,
    Direction? Direction,
    DateTimeOffset StartedAt,
    int? PeakOffRouteM = null,
    int? StoppedProgressM = null,
    string? LandmarkName = null,
    double? Lat = null,
    double? Lng = null);

public sealed class Alert : Entity, ITenantOwned
{
    public const int NoteMaxLength = 500;
    public const int LandmarkNameMaxLength = RouteLandmark.NameMaxLength;
    public const int Srid = 4326;

    private static readonly GeometryFactory Points = new(new PrecisionModel(), Srid);

    private Alert()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid LineId { get; private set; }

    public Guid BusId { get; private set; }

    public Guid DriverId { get; private set; }

    public Guid ShiftId { get; private set; }

    public Guid? TripId { get; private set; }

    public Direction? Direction { get; private set; }

    public AlertType Type { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public AlertCloseReason? CloseReason { get; private set; }

    public int? PeakOffRouteM { get; private set; }

    public int? StoppedProgressM { get; private set; }

    public string? LandmarkName { get; private set; }

    public Point? Location { get; private set; }

    public Guid? AcknowledgedByUserId { get; private set; }

    public DateTimeOffset? AcknowledgedAt { get; private set; }

    public string? Note { get; private set; }

    public AlertStatus Status => ClosedAt is null ? AlertStatus.Open : AlertStatus.Closed;

    public static Alert Open(AlertOpening opening, DateTimeOffset openedAt)
    {
        ArgumentNullException.ThrowIfNull(opening);
        if (opening.LineId == Guid.Empty || opening.BusId == Guid.Empty || opening.DriverId == Guid.Empty || opening.ShiftId == Guid.Empty)
        {
            throw new DomainException("La alerta necesita línea, bus, chofer y turno.");
        }

        if (!Enum.IsDefined(opening.Type))
        {
            throw new DomainException("El tipo de alerta no es válido.");
        }

        var opened = openedAt.ToUniversalTime();
        var started = opening.StartedAt.ToUniversalTime();
        return new Alert
        {
            LineId = opening.LineId,
            BusId = opening.BusId,
            DriverId = opening.DriverId,
            ShiftId = opening.ShiftId,
            TripId = opening.TripId == Guid.Empty ? null : opening.TripId,
            Direction = opening.Direction,
            Type = opening.Type,
            StartedAt = started > opened ? opened : started,
            OpenedAt = opened,
            PeakOffRouteM = opening.PeakOffRouteM is { } peak ? Math.Max(0, peak) : null,
            StoppedProgressM = opening.StoppedProgressM is { } progress ? Math.Max(0, progress) : null,
            LandmarkName = Truncate(opening.LandmarkName),
            Location = opening is { Lat: { } lat, Lng: { } lng } && double.IsFinite(lat) && double.IsFinite(lng)
                ? Points.CreatePoint(new Coordinate(lng, lat))
                : null,
        };
    }

    public static string? NormalizeNote(string? note)
    {
        if (string.IsNullOrWhiteSpace(note))
        {
            return null;
        }

        var trimmed = note.Trim();
        return trimmed.Length <= NoteMaxLength
            ? trimmed
            : throw new DomainException($"La nota no puede tener más de {NoteMaxLength} caracteres.");
    }

    private static string? Truncate(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var trimmed = name.Trim();
        return trimmed.Length <= LandmarkNameMaxLength ? trimmed : trimmed[..LandmarkNameMaxLength];
    }
}
