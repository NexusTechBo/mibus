using MiBus.Application.Tracking.Live;
using MiBus.Application.Tracking.Projection;

namespace MiBus.UnitTests.Tracking;

public sealed class AverageSpeedTests
{
    private const long T0 = 1_800_000_000_000;

    private static ProgressSample At(int seconds, double progressM) => new(T0 + (seconds * 1000L), progressM);

    [Fact]
    public void Append_KeepsSamplesAtLeastThirtySecondsApart()
    {
        IReadOnlyList<ProgressSample> samples = [];
        foreach (var seconds in new[] { 0, 5, 10, 29, 30, 35, 59, 60 })
        {
            samples = AverageSpeed.Append(samples, At(seconds, seconds * 5));
        }

        Assert.Equal([At(0, 0), At(30, 150), At(60, 300)], samples);
    }

    [Fact]
    public void Append_DropsSamplesOlderThanFiveMinutesAndKeepsAtMostEleven()
    {
        IReadOnlyList<ProgressSample> samples = [];
        for (var seconds = 0; seconds <= 600; seconds += 30)
        {
            samples = AverageSpeed.Append(samples, At(seconds, seconds));
        }

        Assert.Equal(AverageSpeed.MaxSamples, samples.Count);
        Assert.Equal(At(300, 300), samples[0]);
        Assert.Equal(At(600, 600), samples[^1]);
    }

    [Fact]
    public void Append_OlderPosition_LeavesSamplesUnchanged()
    {
        IReadOnlyList<ProgressSample> samples = [At(0, 0), At(30, 100)];

        var result = AverageSpeed.Append(samples, At(10, 40));

        Assert.Same(samples, result);
    }

    [Fact]
    public void AverageKmh_LessThanSixtySeconds_IsNull()
    {
        Assert.Null(AverageSpeed.AverageKmh([At(0, 0), At(30, 150)], At(59, 300)));
        Assert.Null(AverageSpeed.AverageKmh([], At(120, 300)));
    }

    [Fact]
    public void AverageKmh_UsesTheOldestSampleAndTheCurrentPosition()
    {
        var kmh = AverageSpeed.AverageKmh([At(0, 0), At(30, 100), At(60, 200)], At(90, 500));

        Assert.Equal(500 / 90.0 * 3.6, kmh!.Value, 6);
    }

    [Fact]
    public void AverageKmh_GoingBackwards_IsZero()
    {
        Assert.Equal(0, AverageSpeed.AverageKmh([At(0, 500)], At(60, 400)));
    }
}
