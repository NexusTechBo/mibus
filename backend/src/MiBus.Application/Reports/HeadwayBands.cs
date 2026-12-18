using System.Globalization;

namespace MiBus.Application.Reports;

public sealed record HeadwayBand(string Key, string Label, TimeOnly FromLocal, TimeOnly ToLocal)
{
    public bool Contains(TimeOnly localTime) => localTime >= FromLocal && localTime < ToLocal;

    public HeadwayBandResponse ToResponse() => new(Key, Label, Format(FromLocal), Format(ToLocal));

    private static string Format(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);
}

public static class HeadwayBands
{
    public static readonly TimeSpan MaxHeadway = TimeSpan.FromMinutes(60);

    public static IReadOnlyList<HeadwayBand> All { get; } =
    [
        new("06-09", "Pico de la mañana (06:00–09:00)", new TimeOnly(6, 0), new TimeOnly(9, 0)),
        new("09-12", "Media mañana (09:00–12:00)", new TimeOnly(9, 0), new TimeOnly(12, 0)),
        new("12-17", "Mediodía y tarde (12:00–17:00)", new TimeOnly(12, 0), new TimeOnly(17, 0)),
        new("17-21", "Pico de la tarde (17:00–21:00)", new TimeOnly(17, 0), new TimeOnly(21, 0)),
    ];

    public static HeadwayBand? Find(TimeOnly localTime) => All.FirstOrDefault(band => band.Contains(localTime));
}
