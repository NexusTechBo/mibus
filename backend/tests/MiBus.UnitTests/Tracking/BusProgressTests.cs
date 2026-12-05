using MiBus.Application.Tracking.Contracts;

namespace MiBus.UnitTests.Tracking;

public sealed class BusProgressTests
{
    [Fact]
    public void From_RoundsTheProgressAndKeepsTheTripAndTime()
    {
        var state = LiveBuses.At(1234.5, "27");

        var progress = BusProgress.From(state);

        Assert.Equal(new BusProgress(state.TripId, 1235, 3000, state.RecordedAt), progress);
    }

    [Theory]
    [InlineData(-3.2, 0)]
    [InlineData(3010.0, 3000)]
    public void From_ClampsTheProgressToTheRoute(double progressM, int expected)
    {
        Assert.Equal(expected, BusProgress.From(LiveBuses.At(progressM, "27"))!.ProgressM);
    }

    [Fact]
    public void From_WithoutProgressOrRouteLength_IsNull()
    {
        Assert.Null(BusProgress.From(LiveBuses.At(null, "27")));
        Assert.Null(BusProgress.From(LiveBuses.At(500, "27") with { RouteLengthM = null }));
    }
}
