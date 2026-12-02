using MiBus.Domain.Common;
using NetTopologySuite.Geometries;

namespace MiBus.Domain.Routes;

public sealed class Route : Entity, ITenantOwned
{
    public const int MaxLandmarks = 50;

    private readonly List<RouteLandmark> _landmarks = [];

    private Route()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid LineId { get; private set; }

    public Direction Direction { get; private set; }

    public int Version { get; private set; }

    public RouteStatus Status { get; private set; }

    public LineString Geometry { get; private set; } = null!;

    public LineString DisplayGeometry { get; private set; } = null!;

    public int LengthM { get; private set; }

    public Guid? PublishedBy { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public IReadOnlyList<RouteLandmark> Landmarks => _landmarks;

    public bool IsDraft => Status == RouteStatus.Draft;

    public static Route CreateDraft(
        Guid lineId,
        Direction direction,
        int version,
        RoutePath path,
        IReadOnlyCollection<LandmarkPlacement> landmarks)
    {
        if (lineId == Guid.Empty)
        {
            throw new DomainException("Seleccione la línea de la ruta.");
        }

        if (!Enum.IsDefined(direction))
        {
            throw new DomainException("El sentido de la ruta no es válido.");
        }

        if (version < 1)
        {
            throw new DomainException("La versión de la ruta no es válida.");
        }

        var route = new Route
        {
            LineId = lineId,
            Direction = direction,
            Version = version,
            Status = RouteStatus.Draft,
        };
        route.ReplacePath(path, landmarks);
        return route;
    }

    public Route CopyAsDraft(int version)
    {
        if (IsDraft)
        {
            throw new DomainException("La ruta ya es un borrador.");
        }

        return CreateDraft(
            LineId,
            Direction,
            version,
            new RoutePath((LineString)Geometry.Copy(), (LineString)DisplayGeometry.Copy(), LengthM),
            [.. _landmarks.Select(landmark => landmark.ToPlacement())]);
    }

    public void ReplacePath(RoutePath path, IReadOnlyCollection<LandmarkPlacement> landmarks)
    {
        EnsureDraft();
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(landmarks);
        if (landmarks.Count > MaxLandmarks)
        {
            throw new DomainException($"Una ruta puede tener como máximo {MaxLandmarks} puntos de referencia.");
        }

        if (landmarks.Any(landmark => landmark.ProgressM > path.LengthM))
        {
            throw new DomainException("Un punto de referencia queda fuera del recorrido de la ruta.");
        }

        Geometry = path.Geometry;
        DisplayGeometry = path.DisplayGeometry;
        LengthM = path.LengthM;
        _landmarks.Clear();
        _landmarks.AddRange(landmarks
            .OrderBy(landmark => landmark.ProgressM)
            .ThenBy(landmark => landmark.Name, StringComparer.Ordinal)
            .Select(landmark => RouteLandmark.Place(this, landmark)));
    }

    public void Publish(Guid? publishedBy, DateTimeOffset publishedAt)
    {
        EnsureDraft();
        if (publishedBy == Guid.Empty)
        {
            throw new DomainException("El usuario que publica la ruta no es válido.");
        }

        Status = RouteStatus.Published;
        PublishedBy = publishedBy;
        PublishedAt = publishedAt;
    }

    public void Archive()
    {
        if (Status != RouteStatus.Published)
        {
            throw new DomainException("Solo una ruta publicada se puede archivar.");
        }

        Status = RouteStatus.Archived;
    }

    private void EnsureDraft()
    {
        if (!IsDraft)
        {
            throw new DomainException("Solo se puede modificar una ruta en borrador.");
        }
    }
}
