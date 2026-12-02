using NetTopologySuite.Geometries;
using ProjNet.CoordinateSystems;
using ProjNet.CoordinateSystems.Transformations;

namespace MiBus.Infrastructure.Geography;

internal static class Utm19S
{
    public const int Srid = 32719;

    public static readonly GeometryFactory Factory = new(new PrecisionModel(), Srid);

    public static readonly MathTransform ToUtm = CreateTransform(toUtm: true);

    public static readonly MathTransform FromUtm = CreateTransform(toUtm: false);

    public static Coordinate Project(Coordinate coordinate, MathTransform transform)
    {
        var (x, y) = transform.Transform(coordinate.X, coordinate.Y);
        return new Coordinate(x, y);
    }

    public static Geometry ToMetric(Geometry geometry)
    {
        var metric = Factory.CreateGeometry(geometry);
        metric.Apply(new ProjectionFilter(ToUtm));
        metric.GeometryChanged();
        return metric;
    }

    private static MathTransform CreateTransform(bool toUtm)
    {
        var geographic = GeographicCoordinateSystem.WGS84;
        var utm = ProjectedCoordinateSystem.WGS84_UTM(19, false);
        var factory = new CoordinateTransformationFactory();
        return (toUtm
                ? factory.CreateFromCoordinateSystems(geographic, utm)
                : factory.CreateFromCoordinateSystems(utm, geographic))
            .MathTransform;
    }

    private sealed class ProjectionFilter(MathTransform transform) : IEntireCoordinateSequenceFilter
    {
        public bool Done => false;

        public bool GeometryChanged => true;

        public void Filter(CoordinateSequence seq)
        {
            for (var index = 0; index < seq.Count; index++)
            {
                var (x, y) = transform.Transform(seq.GetX(index), seq.GetY(index));
                seq.SetX(index, x);
                seq.SetY(index, y);
            }
        }
    }
}
