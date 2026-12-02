using FluentValidation;
using MiBus.Application.Geography;
using MiBus.Application.Routes;
using MiBus.Domain;
using MiBus.Domain.Routes;
using MiBus.Infrastructure.Geography;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;

namespace MiBus.UnitTests.Routes;

public sealed class RoutePlannerTests
{
    private const double Longitude = -66.16;
    private const double Latitude = -17.40;
    private const double MetersPerDegree = 111_320;

    private static readonly ProjNetRouteGeometryCalculator Calculator = new();

    private readonly RoutePlanner _planner = new(Calculator, Options.Create(new ServiceAreaOptions()));

    [Fact]
    public void Plan_ValidRoute_RemovesRepeatedVertices_MeasuresInUtm_AndSimplifiesTheDisplayGeometry()
    {
        var positions = North(2000, stepM: 50).SelectMany(p => new[] { p, p }).ToList();

        var plan = _planner.Plan(Input(positions), []);

        Assert.Equal(41, plan.Path.Geometry.NumPoints);
        Assert.InRange(plan.Path.LengthM, 1990, 2010);
        Assert.Equal(2, plan.Path.DisplayGeometry.NumPoints);
        Assert.Equal(RouteGeometry.Srid, plan.Path.DisplayGeometry.SRID);
        Assert.All(plan.Path.DisplayGeometry.Coordinates, c =>
        {
            Assert.Equal(Math.Round(c.X, 6), c.X);
            Assert.Equal(Math.Round(c.Y, 6), c.Y);
        });
    }

    [Fact]
    public void Plan_AcceptsAFeatureWithALineString()
    {
        var feature = new LineStringInput(
            GeoJsonLineStringInputType.Feature,
            Geometry: new LineStringGeometry(GeoJsonLineStringType.LineString, North(800)));

        Assert.InRange(_planner.Plan(feature, []).Path.LengthM, 795, 805);
    }

    [Fact]
    public void Plan_PointOutsideTheServiceArea_IsRejectedWithItsIndex()
    {
        var positions = North(1000);
        positions[2] = [-65.5, Latitude];

        var error = Assert.Throws<ValidationException>(() => _planner.Plan(Input(positions), []));

        var failure = Assert.Single(error.Errors);
        Assert.Equal("geometry.coordinates[2]", failure.PropertyName);
        Assert.Contains("fuera del área de servicio", failure.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_UsesTheConfiguredServiceArea()
    {
        var narrow = new ServiceAreaOptions { MinLongitude = -66.20, MaxLongitude = -66.17, MinLatitude = -17.45, MaxLatitude = -17.35 };
        var planner = new RoutePlanner(Calculator, Options.Create(narrow));

        var error = Assert.Throws<ValidationException>(() => planner.Plan(Input(North(1000)), []));

        Assert.Equal("geometry.coordinates[0]", error.Errors.First().PropertyName);
    }

    [Fact]
    public void Plan_JumpLongerThanOneKilometer_IsRejected()
    {
        List<double[]> positions = [[Longitude, Latitude], [Longitude, Latitude + (400 / MetersPerDegree)], [Longitude, Latitude + (1500 / MetersPerDegree)]];

        var error = Assert.Throws<ValidationException>(() => _planner.Plan(Input(positions), []));

        var failure = Assert.Single(error.Errors);
        Assert.Equal("geometry.coordinates[2]", failure.PropertyName);
        Assert.Contains("entre los puntos 2 y 3", failure.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_JumpIndex_RefersToTheOriginalPositions_AfterRemovingRepeatedOnes()
    {
        List<double[]> positions = [[Longitude, Latitude], [Longitude, Latitude], [Longitude, Latitude + (1100 / MetersPerDegree)]];

        var error = Assert.Throws<ValidationException>(() => _planner.Plan(Input(positions), []));

        Assert.Contains("entre los puntos 1 y 3", Assert.Single(error.Errors).ErrorMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(480)]
    [InlineData(100)]
    public void Plan_RouteShorterThan500Meters_IsRejected(int lengthM)
    {
        var error = Assert.Throws<ValidationException>(() => _planner.Plan(Input(North(lengthM)), []));

        Assert.Equal("geometry", Assert.Single(error.Errors).PropertyName);
    }

    [Fact]
    public void Plan_RouteLongerThan100Kilometers_IsRejected()
    {
        var positions = new List<double[]>();
        for (var leg = 0; leg < 3; leg++)
        {
            var going = North(45_000, stepM: 900, longitude: Longitude + (leg * 0.005), latitude: -17.78);
            positions.AddRange(leg % 2 == 0 ? going : Enumerable.Reverse(going));
        }

        var error = Assert.Throws<ValidationException>(() => _planner.Plan(Input(positions), []));

        Assert.Contains("no puede medir más de 100 km", Assert.Single(error.Errors).ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_TooManyOrTooFewDistinctVertices_IsRejected()
    {
        var tooMany = Enumerable.Range(0, RoutePlanner.MaxVertices + 1)
            .Select(i => new[] { Longitude, Latitude + (i * 0.5 / MetersPerDegree) })
            .ToList();
        List<double[]> repeated = [[Longitude, Latitude], [Longitude, Latitude], [Longitude, Latitude]];

        Assert.Throws<ValidationException>(() => _planner.Plan(Input(tooMany), []));
        var error = Assert.Throws<ValidationException>(() => _planner.Plan(Input(repeated), []));
        Assert.Contains("al menos 2 puntos distintos", Assert.Single(error.Errors).ErrorMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(new double[] { -66.16 })]
    [InlineData(new double[] { -66.16, -17.4, 2600, 1 })]
    [InlineData(new double[] { -66.16, double.NaN })]
    [InlineData(new double[] { -66.16, -95 })]
    public void Plan_InvalidPosition_IsRejected(double[] position)
    {
        var positions = North(1000);
        positions[1] = position;

        var error = Assert.Throws<ValidationException>(() => _planner.Plan(Input(positions), []));

        Assert.Equal("geometry.coordinates[1]", Assert.Single(error.Errors).PropertyName);
    }

    [Fact]
    public void Plan_RacketRoute_IsAccepted_AndWarnedAsSelfIntersecting()
    {
        List<double[]> racket = [Offset(0, 0), Offset(0, 400), Offset(0, 800), Offset(300, 800), Offset(300, 500), Offset(-200, 500)];

        var plan = _planner.Plan(Input(racket), []);
        var warnings = new RouteWarnings(Calculator).For(Direction.Outbound, plan.Path.Geometry, opposite: null);

        Assert.InRange(plan.Path.LengthM, 1895, 1905);
        Assert.Equal(RouteWarningCodes.SelfIntersection, Assert.Single(warnings).Code);
    }

    [Fact]
    public void Warnings_CompareTheOutboundStartWithTheInboundEnd_AndViceVersa()
    {
        var outbound = Line(North(1000));
        var closing = Line([.. Enumerable.Reverse(North(1000, longitude: Longitude + 0.002))]);
        var farAway = Line(North(1000, longitude: Longitude + 0.01));
        var warnings = new RouteWarnings(Calculator);

        Assert.Empty(warnings.For(Direction.Outbound, outbound, closing));
        Assert.Empty(warnings.For(Direction.Inbound, closing, outbound));
        var apart = warnings.For(Direction.Inbound, farAway, outbound);
        Assert.Equal(2, apart.Count);
        Assert.All(apart, w => Assert.Equal(RouteWarningCodes.EndpointsApart, w.Code));
        Assert.Contains("El inicio de la ida está a", apart[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_LandmarksAreProjectedOntoTheRoute_AndTheRouteOrdersThemByProgress()
    {
        List<RouteLandmarkInput> landmarks =
        [
            Landmark("Inicio", Offset(0, -30)),
            Landmark("Medio", Offset(-140, 500)),
            Landmark("Final", Offset(60, 1000)),
        ];

        var plan = _planner.Plan(Input(North(1000)), landmarks);
        var route = Route.CreateDraft(Guid.NewGuid(), Direction.Outbound, 1, plan.Path, plan.Landmarks);

        Assert.Equal(["Inicio", "Medio", "Final"], route.Landmarks.Select(l => l.Name));
        Assert.Equal(0, route.Landmarks[0].ProgressM);
        Assert.InRange(route.Landmarks[1].ProgressM, 495, 505);
        Assert.Equal(plan.Path.LengthM, route.Landmarks[2].ProgressM);
    }

    [Fact]
    public void Plan_LandmarksOutOfRouteOrder_AreRejectedWithAHint()
    {
        List<RouteLandmarkInput> landmarks = [Landmark("Final", Offset(0, 1000)), Landmark("Inicio", Offset(0, 0))];

        var error = Assert.Throws<ValidationException>(() => _planner.Plan(Input(North(1000)), landmarks));

        var failure = Assert.Single(error.Errors);
        Assert.Equal("landmarks[1].point", failure.PropertyName);
        Assert.Contains("en el orden del recorrido", failure.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_RacketRoute_LandmarksOnTheSharedStem_GetTheProgressOfTheirPass()
    {
        List<double[]> racket =
        [
            Offset(0, 0), Offset(0, 250), Offset(0, 500), Offset(300, 500), Offset(300, 800), Offset(0, 800),
            Offset(0, 500), Offset(0, 250), Offset(0, 0),
        ];
        List<RouteLandmarkInput> landmarks =
        [
            Landmark("Mercado (ida)", Offset(20, 250)),
            Landmark("Plaza del lazo", Offset(300, 650)),
            Landmark("Mercado (vuelta)", Offset(-20, 250)),
            Landmark("Terminal", Offset(0, 10)),
        ];

        var plan = _planner.Plan(Input(racket), landmarks);

        Assert.InRange(plan.Path.LengthM, 2180, 2220);
        Assert.InRange(plan.Landmarks[0].ProgressM, 240, 260);
        Assert.InRange(plan.Landmarks[1].ProgressM, 940, 970);
        Assert.InRange(plan.Landmarks[2].ProgressM, 1930, 1960);
        Assert.InRange(plan.Landmarks[3].ProgressM, 2170, 2220);
    }

    [Fact]
    public void Plan_LandmarkFartherThan150MetersFromTheRoute_IsRejected()
    {
        List<RouteLandmarkInput> landmarks = [Landmark("Cerca", Offset(140, 300)), Landmark("Lejos", Offset(170, 600))];

        var error = Assert.Throws<ValidationException>(() => _planner.Plan(Input(North(1000)), landmarks));

        var failure = Assert.Single(error.Errors);
        Assert.Equal("landmarks[1].point", failure.PropertyName);
        Assert.Contains("«Lejos» está a 170 m", failure.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Measure_FindsTheLongestSegment()
    {
        List<double[]> positions = [[Longitude, Latitude], [Longitude, Latitude + (100 / MetersPerDegree)], [Longitude, Latitude + (900 / MetersPerDegree)]];

        var measurement = Calculator.Measure(Line(positions));

        Assert.Equal(1, measurement.LongestSegment.FromIndex);
        Assert.InRange(measurement.LongestSegment.LengthM, 795, 805);
    }

    private static List<double[]> North(double lengthM, double stepM = 200, double longitude = Longitude, double latitude = Latitude)
    {
        var steps = (int)Math.Ceiling(lengthM / stepM);
        return [.. Enumerable.Range(0, steps + 1).Select(i => new[] { longitude, latitude + (Math.Min(i * stepM, lengthM) / MetersPerDegree) })];
    }

    private static double[] Offset(double eastM, double northM) =>
        [Longitude + (eastM / (MetersPerDegree * Math.Cos(Latitude * Math.PI / 180))), Latitude + (northM / MetersPerDegree)];

    private static LineStringInput Input(IReadOnlyList<double[]> positions) =>
        new(GeoJsonLineStringInputType.LineString, positions);

    private static RouteLandmarkInput Landmark(string name, double[] position) =>
        new(name, new PointGeometry(GeoJsonPointType.Point, position));

    private static LineString Line(IEnumerable<double[]> positions) =>
        GeoJsonGeometry.ToLineString(positions.Select(p => new Coordinate(p[0], p[1])));
}
