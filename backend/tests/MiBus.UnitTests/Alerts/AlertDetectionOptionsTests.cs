using MiBus.Application.Alerts;

namespace MiBus.UnitTests.Alerts;

public sealed class AlertDetectionOptionsTests
{
    [Fact]
    public void TheDefaults_AreValid() => Assert.True(new AlertDetectionOptions().IsValid);

    [Theory]
    [InlineData(30, 30, true)]
    [InlineData(30, 1800, true)]
    [InlineData(30, 29, false)]
    [InlineData(30, 0, false)]
    [InlineData(30, 1801, false)]
    [InlineData(0, 60, false)]
    public void ResolveAfter_IsBetween30SecondsAnd30Minutes_AndTheIntervalIsPositive(int intervalSeconds, int resolveAfterSeconds, bool valid) =>
        Assert.Equal(
            valid,
            new AlertDetectionOptions
            {
                Interval = TimeSpan.FromSeconds(intervalSeconds),
                ResolveAfter = TimeSpan.FromSeconds(resolveAfterSeconds),
            }.IsValid);
}
