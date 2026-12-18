using MiBus.LoadSim;

namespace MiBus.UnitTests.LoadSim;

public sealed class TripProgressTests
{
    private static readonly double[][] Northward = [[-66.5, -17.70], [-66.5, -17.69], [-66.5, -17.68]];
    private static readonly double[][] Southward = [[-66.499, -17.68], [-66.499, -17.70]];

    [Fact]
    public void TheWalker_StopsAtTheEndOfTheRoute_InsteadOfJumpingToTheStart()
    {
        var walker = new RouteWalker(Northward);
        var random = new Random(1);

        var end = walker.At(walker.LengthM, random, 0);
        var beyond = walker.At(walker.LengthM + 500, random, 0);

        Assert.Equal((-17.68, -66.5), (Math.Round(end.Lat, 6), Math.Round(end.Lng, 6)));
        Assert.Equal((Math.Round(end.Lat, 6), Math.Round(end.Lng, 6)), (Math.Round(beyond.Lat, 6), Math.Round(beyond.Lng, 6)));
        Assert.False(walker.IsMidRoute(walker.LengthM + 500, 100));
    }

    [Fact]
    public void AtTheEndOfTheRoute_TheNextTripStartsAtTheBeginningOfTheOtherDirection()
    {
        var routes = LineRoutes.From([Route("Outbound", Northward), Route("Inbound", Southward)]);
        var trip = new TripProgress(routes, LineRoutes.Outbound, routes.For(LineRoutes.Outbound).LengthM - 50);
        var random = new Random(1);

        trip.Advance(80);
        Assert.True(trip.AtTerminal);
        Assert.Equal(LineRoutes.Inbound, trip.NextDirection);
        trip.Advance(80);
        Assert.Equal(routes.For(LineRoutes.Outbound).LengthM, trip.DistanceM);

        trip.StartNextTrip();
        var start = trip.Route.At(trip.DistanceM, random, 0);

        Assert.Equal((LineRoutes.Inbound, 0.0, false), (trip.Direction, trip.DistanceM, trip.AtTerminal));
        Assert.Equal((-17.68, -66.499), (Math.Round(start.Lat, 6), Math.Round(start.Lng, 6)));
        trip.Advance(trip.Route.LengthM);
        trip.StartNextTrip();
        Assert.Equal(LineRoutes.Outbound, trip.Direction);
    }

    [Fact]
    public void WithoutAPublishedReturnRoute_TheOtherDirectionWalksTheSameRouteBackwards()
    {
        var routes = LineRoutes.From([Route("Outbound", Northward)]);
        var random = new Random(1);

        var inboundStart = routes.For(LineRoutes.Inbound).At(0, random, 0);
        var inboundEnd = routes.For(LineRoutes.Inbound).At(routes.For(LineRoutes.Inbound).LengthM, random, 0);

        Assert.Equal(routes.For(LineRoutes.Outbound).LengthM, routes.For(LineRoutes.Inbound).LengthM, 6);
        Assert.Equal(-17.68, Math.Round(inboundStart.Lat, 6));
        Assert.Equal(-17.70, Math.Round(inboundEnd.Lat, 6));
        Assert.Throws<InvalidOperationException>(() => LineRoutes.From([]));
    }

    private static PublicRoute Route(string direction, double[][] coordinates) => new(direction, new LineGeometry(coordinates));
}
