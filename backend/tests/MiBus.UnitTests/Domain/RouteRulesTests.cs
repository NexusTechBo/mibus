using MiBus.Application.Geography;
using MiBus.Domain;
using MiBus.Domain.Common;
using MiBus.Domain.Routes;
using NetTopologySuite.Geometries;

namespace MiBus.UnitTests.Domain;

public sealed class RouteRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateDraft_StartsAsADraftWithoutPublication()
    {
        var route = Draft();

        Assert.Equal((RouteStatus.Draft, 1, (Guid?)null, (DateTimeOffset?)null), (route.Status, route.Version, route.PublishedBy, route.PublishedAt));
        Assert.True(route.IsDraft);
    }

    [Fact]
    public void CreateDraft_WithInvalidData_Throws()
    {
        Assert.Throws<DomainException>(() => Route.CreateDraft(Guid.Empty, Direction.Outbound, 1, Path(), []));
        Assert.Throws<DomainException>(() => Route.CreateDraft(Guid.NewGuid(), (Direction)7, 1, Path(), []));
        Assert.Throws<DomainException>(() => Route.CreateDraft(Guid.NewGuid(), Direction.Outbound, 0, Path(), []));
        Assert.Throws<DomainException>(() => Route.CreateDraft(Guid.NewGuid(), Direction.Outbound, 1, Path(), [Landmark("Lejos", 5000)]));
        Assert.Throws<DomainException>(() => Route.CreateDraft(
            Guid.NewGuid(), Direction.Outbound, 1, Path(), [.. Enumerable.Range(0, Route.MaxLandmarks + 1).Select(i => Landmark($"P{i}", i))]));
    }

    [Fact]
    public void RoutePath_RequiresWgs84LineStringsAndPositiveLength()
    {
        var metric = new GeometryFactory(new PrecisionModel(), 32719).CreateLineString([new Coordinate(0, 0), new Coordinate(1, 1)]);

        Assert.Throws<DomainException>(() => new RoutePath(metric, metric, 10));
        Assert.Throws<DomainException>(() => new RoutePath(Line(), Line(), 0));
        Assert.Throws<DomainException>(() => new LandmarkPlacement(" ", Point(), 0));
        Assert.Throws<DomainException>(() => new LandmarkPlacement("Plaza", Point(), -1));
    }

    [Fact]
    public void Publish_ThenArchive_FollowTheOnlyAllowedTransitions()
    {
        var route = Draft();
        var publisher = Guid.NewGuid();

        Assert.Throws<DomainException>(route.Archive);
        route.Publish(publisher, Now);
        Assert.Equal((RouteStatus.Published, (Guid?)publisher, (DateTimeOffset?)Now), (route.Status, route.PublishedBy, route.PublishedAt));
        Assert.Throws<DomainException>(() => route.Publish(publisher, Now));
        Assert.Throws<DomainException>(() => route.ReplacePath(Path(), []));
        route.Archive();
        Assert.Equal(RouteStatus.Archived, route.Status);
        Assert.Throws<DomainException>(route.Archive);
        Assert.Throws<DomainException>(() => route.ReplacePath(Path(), []));
        Assert.Throws<DomainException>(() => Draft().Publish(Guid.Empty, Now));
    }

    [Fact]
    public void CopyAsDraft_CopiesGeometryAndLandmarks_IntoANewVersion()
    {
        var route = Draft(Landmark("Plaza", 100), Landmark("Mercado", 50));
        route.Publish(Guid.NewGuid(), Now);

        var copy = route.CopyAsDraft(2);

        Assert.NotEqual(route.Id, copy.Id);
        Assert.Equal((RouteStatus.Draft, 2, route.LineId, route.Direction), (copy.Status, copy.Version, copy.LineId, copy.Direction));
        Assert.True(copy.Geometry.EqualsExact(route.Geometry));
        Assert.NotSame(route.Geometry, copy.Geometry);
        Assert.Equal(["Mercado", "Plaza"], copy.Landmarks.Select(l => l.Name));
        Assert.All(copy.Landmarks, l => Assert.Equal(copy.Id, l.RouteId));
        Assert.Throws<DomainException>(() => copy.CopyAsDraft(3));
    }

    private static Route Draft(params LandmarkPlacement[] landmarks) =>
        Route.CreateDraft(Guid.NewGuid(), Direction.Outbound, 1, Path(), landmarks);

    private static RoutePath Path() => new(Line(), Line(), 1000);

    private static LineString Line() =>
        GeoJsonGeometry.ToLineString([new Coordinate(-66.16, -17.40), new Coordinate(-66.16, -17.391)]);

    private static Point Point() => GeoJsonGeometry.Factory.CreatePoint(new Coordinate(-66.16, -17.40));

    private static LandmarkPlacement Landmark(string name, int progressM) => new(name, Point(), progressM);
}
