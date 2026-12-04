using MiBus.Application.Common;
using MiBus.Worker.Jobs;

namespace MiBus.UnitTests.Common;

public sealed class BoliviaTimeTests
{
    private static readonly TimeOnly Cutoff = new(3, 0);

    [Theory]
    [InlineData("2026-12-04T06:59:00Z", "2026-12-03T07:00:00Z")]
    [InlineData("2026-12-04T07:00:00Z", "2026-12-04T07:00:00Z")]
    [InlineData("2026-12-04T07:05:00Z", "2026-12-04T07:00:00Z")]
    [InlineData("2026-12-05T03:59:00Z", "2026-12-04T07:00:00Z")]
    [InlineData("2027-01-01T06:30:00Z", "2026-12-31T07:00:00Z")]
    [InlineData("2027-01-01T05:30:00Z", "2026-12-31T07:00:00Z")]
    [InlineData("2026-12-01T05:00:00Z", "2026-11-30T07:00:00Z")]
    [InlineData("2026-12-01T03:00:00Z", "2026-11-30T07:00:00Z")]
    public void LastOccurrence_IsTheLatestCutoffInLaPazThatAlreadyPassed(string now, string expected)
    {
        var last = BoliviaTime.LastOccurrence(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture), Cutoff);

        Assert.Equal(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), last);
        Assert.Equal(TimeSpan.Zero, last.Offset);
    }

    [Theory]
    [InlineData("2026-12-04T07:29:00Z", "2026-12-04T07:30:00Z")]
    [InlineData("2026-12-04T07:30:00Z", "2026-12-05T07:30:00Z")]
    [InlineData("2026-12-04T23:00:00Z", "2026-12-05T07:30:00Z")]
    [InlineData("2026-12-31T08:00:00Z", "2027-01-01T07:30:00Z")]
    [InlineData("2026-11-30T03:00:00Z", "2026-11-30T07:30:00Z")]
    public void Daily_NextRunIsTheNextLocalTimeInLaPaz(string now, string expected)
    {
        var next = ScheduledJob.Daily(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture), new TimeOnly(3, 30));

        Assert.Equal(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), next);
    }
}
