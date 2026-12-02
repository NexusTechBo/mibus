namespace MiBus.Application.Geography;

public sealed class ServiceAreaOptions
{
    public const string Section = "Geography:ServiceArea";

    public double MinLongitude { get; set; } = -66.60;

    public double MaxLongitude { get; set; } = -65.60;

    public double MinLatitude { get; set; } = -17.80;

    public double MaxLatitude { get; set; } = -17.20;

    public bool IsValid =>
        MinLongitude is >= -180 and <= 180 && MaxLongitude is >= -180 and <= 180
        && MinLatitude is >= -90 and <= 90 && MaxLatitude is >= -90 and <= 90
        && MinLongitude < MaxLongitude && MinLatitude < MaxLatitude;

    public bool Contains(double longitude, double latitude) =>
        longitude >= MinLongitude && longitude <= MaxLongitude && latitude >= MinLatitude && latitude <= MaxLatitude;
}
