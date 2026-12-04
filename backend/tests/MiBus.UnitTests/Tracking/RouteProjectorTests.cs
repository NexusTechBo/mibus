using MiBus.Application.Platform.Seeding;
using MiBus.Application.Tracking.Projection;
using MiBus.Infrastructure.Geography;
using NetTopologySuite.Geometries;
using NetTopologySuite.LinearReferencing;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class RouteProjectorTests
{
    private static readonly ProjectionOptions Options = new();
    private static readonly ProjectedRoute Straight = TestRoutes.Project(TestRoutes.Northward(RouteLongitude, RouteLatitude, 3000), 3000);

    [Fact]
    public void Project_PointOnStraightRoute_ReturnsProgressAndZeroDistance()
    {
        var projection = Straight.Project(TestRoutes.LatitudeAt(RouteLatitude, 1200), RouteLongitude);

        Assert.Equal(1200, projection.ProgressM, 2.0);
        Assert.Equal(0, projection.OffRouteM, 0.5);
    }

    [Fact]
    public void Project_PointBesideTheRoute_ReturnsDistanceToTheRoute()
    {
        var projection = Straight.Project(TestRoutes.LatitudeAt(RouteLatitude, 800), TestRoutes.LongitudeEast(RouteLongitude, RouteLatitude, 50));

        Assert.Equal(800, projection.ProgressM, 2.0);
        Assert.Equal(50, projection.OffRouteM, 1.0);
    }

    [Fact]
    public void Project_PointsBeyondTheEnds_ClampToZeroAndLength()
    {
        var beforeStart = Straight.Project(TestRoutes.LatitudeAt(RouteLatitude, -100), RouteLongitude);
        var afterEnd = Straight.Project(TestRoutes.LatitudeAt(RouteLatitude, 3100), RouteLongitude);

        Assert.Equal(0, beforeStart.ProgressM, 0.01);
        Assert.Equal(100, beforeStart.OffRouteM, 1.0);
        Assert.Equal(3000, afterEnd.ProgressM, 0.01);
        Assert.Equal(100, afterEnd.OffRouteM, 1.0);
    }

    [Fact]
    public void Project_WithWindow_OnlyConsidersThatStretch()
    {
        var projection = Straight.Project(TestRoutes.LatitudeAt(RouteLatitude, 2000), RouteLongitude, new ProjectionWindow(0, 1000));

        Assert.Equal(1000, projection.ProgressM, 2.0);
        Assert.Equal(1000, projection.OffRouteM, 10.0);
    }

    [Fact]
    public void Estimate_FarOffRoute_KeepsThePreviousProgress()
    {
        var previous = new PreviousProgress(1500, Now.AddSeconds(-5));

        var estimate = ProgressEstimator.Estimate(
            Straight,
            TestRoutes.LatitudeAt(RouteLatitude, 1520),
            TestRoutes.LongitudeEast(RouteLongitude, RouteLatitude, 350),
            Now,
            ProjectionStart.Previous,
            previous,
            Options);

        Assert.Equal(1500, estimate.ProgressM);
        Assert.Equal(350, estimate.OffRouteM, 2.0);
    }

    [Fact]
    public void Estimate_FarOffRouteWithoutPrevious_UsesTheGlobalProjection()
    {
        var estimate = ProgressEstimator.Estimate(
            Straight,
            TestRoutes.LatitudeAt(RouteLatitude, 1520),
            TestRoutes.LongitudeEast(RouteLongitude, RouteLatitude, 350),
            Now,
            ProjectionStart.Global,
            null,
            Options);

        Assert.Equal(1520, estimate.ProgressM, 2.0);
    }

    [Fact]
    public void Estimate_TripStartOnALoopRoute_PicksTheStartInsteadOfTheEnd()
    {
        var loop = TestRoutes.Project(Loop(RouteLongitude, RouteLatitude, sideM: 800));
        var nearStartAndEnd = (Lat: TestRoutes.LatitudeAt(RouteLatitude, 3), Lng: TestRoutes.LongitudeEast(RouteLongitude, RouteLatitude, 12));

        var global = ProgressEstimator.Estimate(loop, nearStartAndEnd.Lat, nearStartAndEnd.Lng, Now, ProjectionStart.Global, null, Options);
        var tripStart = ProgressEstimator.Estimate(loop, nearStartAndEnd.Lat, nearStartAndEnd.Lng, Now, ProjectionStart.TripStart, null, Options);

        Assert.True(tripStart.ProgressM < 50, $"avance {tripStart.ProgressM}");
        Assert.True(global.ProgressM > loop.LengthM - 50, $"avance global {global.ProgressM}");
    }

    [Fact]
    public void Estimate_RacketRoute_ChainedProjectionFollowsTheBranchItIsOn()
    {
        var racket = TestRoutes.Project(TestRoutes.Line(
            (RouteLongitude, RouteLatitude),
            (RouteLongitude, TestRoutes.LatitudeAt(RouteLatitude, 1000)),
            (TestRoutes.LongitudeEast(RouteLongitude, RouteLatitude, 25), TestRoutes.LatitudeAt(RouteLatitude, 1000)),
            (TestRoutes.LongitudeEast(RouteLongitude, RouteLatitude, 25), RouteLatitude)));
        (double NorthM, double EastM)[] track =
        [
            (100, 14), (300, 14), (500, 14), (700, 14), (1000, 12.5), (800, 11), (600, 11), (400, 11), (200, 11),
        ];
        PreviousProgress? previous = null;
        var progress = new List<double>();
        var time = Now;

        foreach (var (north, east) in track)
        {
            var estimate = ProgressEstimator.Estimate(
                racket,
                TestRoutes.LatitudeAt(RouteLatitude, north),
                TestRoutes.LongitudeEast(RouteLongitude, RouteLatitude, east),
                time,
                previous is null ? ProjectionStart.TripStart : ProjectionStart.Previous,
                previous,
                Options);
            progress.Add(estimate.ProgressM);
            previous = new PreviousProgress(estimate.ProgressM, time);
            time = time.AddSeconds(5);
        }

        var global = racket.Project(TestRoutes.LatitudeAt(RouteLatitude, 500), TestRoutes.LongitudeEast(RouteLongitude, RouteLatitude, 14));
        Assert.True(global.ProgressM > 1000, "la proyección global elige la rama equivocada");
        Assert.Equal(progress.Order(), progress);
        Assert.Equal(500, progress[2], 5.0);
        Assert.Equal(racket.LengthM - 200, progress[^1], 5.0);
    }

    [Fact]
    public void Estimate_AfterALongGap_JumpsToTheGlobalProjection()
    {
        var previous = new PreviousProgress(200, Now.AddSeconds(-30));

        var estimate = ProgressEstimator.Estimate(
            Straight, TestRoutes.LatitudeAt(RouteLatitude, 2500), RouteLongitude, Now, ProjectionStart.Previous, previous, Options);

        Assert.True(estimate.Jumped);
        Assert.Equal(2500, estimate.ProgressM, 2.0);
    }

    [Fact]
    public void Estimate_WithinTheWindow_DoesNotJump()
    {
        var previous = new PreviousProgress(200, Now.AddSeconds(-5));

        var estimate = ProgressEstimator.Estimate(
            Straight, TestRoutes.LatitudeAt(RouteLatitude, 260), RouteLongitude, Now, ProjectionStart.Previous, previous, Options);

        Assert.False(estimate.Jumped);
        Assert.Equal(260, estimate.ProgressM, 2.0);
    }

    [Fact]
    public void Project_MatchesLengthIndexedLineOnRandomPoints()
    {
        var random = new Random(4535);
        var coordinates = new List<Coordinate> { new(RouteLongitude, RouteLatitude) };
        for (var i = 0; i < 40; i++)
        {
            var last = coordinates[^1];
            coordinates.Add(new Coordinate(last.X + ((random.NextDouble() - 0.3) * 0.004), last.Y + ((random.NextDouble() - 0.3) * 0.004)));
        }

        var geometry = TestRoutes.Factory.CreateLineString([.. coordinates]);
        var route = TestRoutes.Project(geometry);
        var metric = Utm19S.Factory.CreateLineString([.. coordinates.Select(c => Utm19S.Project(c, Utm19S.ToUtm))]);
        var oracle = new LengthIndexedLine(metric);
        var scale = route.LengthM / route.ComputedLengthM;
        var envelope = geometry.EnvelopeInternal;

        for (var i = 0; i < 1000; i++)
        {
            var lng = envelope.MinX + (random.NextDouble() * envelope.Width);
            var lat = envelope.MinY + (random.NextDouble() * envelope.Height);
            var point = Utm19S.Project(new Coordinate(lng, lat), Utm19S.ToUtm);
            var expectedProgress = oracle.Project(point) * scale;
            var expectedDistance = oracle.ExtractPoint(oracle.Project(point)).Distance(point);

            var projection = route.Project(lat, lng);

            Assert.Equal(expectedProgress, projection.ProgressM, 0.5);
            Assert.Equal(expectedDistance, projection.OffRouteM, 0.5);
        }
    }

    [Theory]
    [InlineData("MiBus.Seeding.linea-105-ida.geojson")]
    [InlineData("MiBus.Seeding.linea-105-vuelta.geojson")]
    public void SeedRoute_ProjectorLength_IsWithinHalfAPercentOfTheStoredLength(string resource)
    {
        var seed = SeedRouteFile.Load(resource);
        var geometry = TestRoutes.Factory.CreateLineString([.. seed.Geometry.Coordinates!.Select(c => new Coordinate(c[0], c[1]))]);
        var storedLength = new ProjNetRouteGeometryCalculator().Measure(geometry).LengthM;

        var route = new Utm19SRouteProjector().Create(geometry, storedLength);

        Assert.Equal(storedLength, route.LengthM);
        Assert.True(Math.Abs(route.ComputedLengthM - storedLength) / storedLength < 0.005);
    }

    private static LineString Loop(double longitude, double latitude, double sideM) => TestRoutes.Line(
        (longitude, latitude),
        (longitude, TestRoutes.LatitudeAt(latitude, sideM)),
        (TestRoutes.LongitudeEast(longitude, latitude, sideM), TestRoutes.LatitudeAt(latitude, sideM)),
        (TestRoutes.LongitudeEast(longitude, latitude, sideM), latitude),
        (TestRoutes.LongitudeEast(longitude, latitude, 10), latitude));
}
