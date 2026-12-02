using FluentValidation;
using MiBus.Application.Geography;
using MiBus.Application.Zones;
using MiBus.Domain.Routes;
using MiBus.Infrastructure.Geography;
using Microsoft.Extensions.Options;

namespace MiBus.UnitTests.Zones;

public sealed class ZonePlannerTests
{
    private const double Longitude = -66.16;
    private const double Latitude = -17.40;
    private const double MetersPerDegree = 111_320;

    private readonly ZonePlanner _planner = new(new ProjNetZoneGeometryCalculator(), Options.Create(new ServiceAreaOptions()));

    [Fact]
    public void Plan_ASquare_MeasuresItsAreaInUtm_AndStoresItCounterClockwise()
    {
        var clockwise = Enumerable.Reverse(Square(1000)).ToList();

        var shape = _planner.Plan(Polygon(clockwise));

        Assert.InRange(shape.AreaM2, 995_000, 1_005_000);
        Assert.True(shape.Geometry.Shell.IsCCW);
        Assert.Equal(RouteGeometry.Srid, shape.Geometry.SRID);
        Assert.Equal(5, shape.Geometry.NumPoints);
    }

    [Fact]
    public void Plan_AnOpenRingWithRepeatedPoints_IsClosedAndCleaned()
    {
        var square = Square(1000);
        List<double[]> open = [square[0], square[0], square[1], square[2], square[3]];

        var shape = _planner.Plan(Polygon(open));

        Assert.Equal(5, shape.Geometry.NumPoints);
        Assert.True(shape.Geometry.Shell.IsClosed);
    }

    [Fact]
    public void Plan_ASelfIntersectingRing_IsRejected()
    {
        var square = Square(1000);

        var error = Assert.Throws<ValidationException>(() => _planner.Plan(Polygon([square[0], square[2], square[1], square[3], square[0]])));

        Assert.Contains("se cruza consigo mismo", Assert.Single(error.Errors).ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_PointsOutsideTheServiceArea_AreRejectedWithTheirIndex()
    {
        var square = Square(1000);
        square[2] = [-65.4, Latitude];

        var error = Assert.Throws<ValidationException>(() => _planner.Plan(Polygon(square)));

        Assert.Equal("geometry.coordinates[0][2]", Assert.Single(error.Errors).PropertyName);
    }

    [Theory]
    [InlineData(50)]
    [InlineData(40_000)]
    public void Plan_TooSmallOrTooLargeZones_AreRejected(double sizeM)
    {
        var square = Square(sizeM);
        if (sizeM > 10_000)
        {
            square = [[-66.55, -17.75], [-66.20, -17.75], [-66.20, -17.25], [-66.55, -17.25], [-66.55, -17.75]];
        }

        var error = Assert.Throws<ValidationException>(() => _planner.Plan(Polygon(square)));

        Assert.Equal("geometry", Assert.Single(error.Errors).PropertyName);
    }

    [Fact]
    public void Plan_HolesOrMissingRings_AreRejected()
    {
        Assert.Throws<ValidationException>(() => _planner.Plan(new PolygonGeometry(GeoJsonPolygonType.Polygon, [Square(1000), Square(100)])));
        Assert.Throws<ValidationException>(() => _planner.Plan(new PolygonGeometry(GeoJsonPolygonType.Polygon, [])));
        Assert.Throws<ValidationException>(() => _planner.Plan(null));
    }

    private static PolygonGeometry Polygon(IReadOnlyList<double[]> ring) => new(GeoJsonPolygonType.Polygon, [ring]);

    private static List<double[]> Square(double sizeM)
    {
        var dLng = sizeM / (MetersPerDegree * Math.Cos(Latitude * Math.PI / 180));
        var dLat = sizeM / MetersPerDegree;
        return
        [
            [Longitude, Latitude],
            [Longitude + dLng, Latitude],
            [Longitude + dLng, Latitude + dLat],
            [Longitude, Latitude + dLat],
            [Longitude, Latitude],
        ];
    }
}
