using MiBus.Domain.Common;

namespace MiBus.Domain.Shifts;

public sealed record TripMeasurement(int DistanceM, int CoveredM, DateTimeOffset? MidCrossedAt);

public sealed record TripMetrics(int DistanceM, int CoveredM, bool Completed, DateTimeOffset? MidCrossedAt);

public static class TripCompletion
{
    public const double DefaultRatio = 0.8;
    public const double MinRatio = 0.5;
    public const double MaxRatio = 1.0;
    public const int OnRouteMaxOffRouteM = 300;

    public static int MidpointM(int routeLengthM) => routeLengthM <= 0 ? 0 : (routeLengthM + 1) / 2;

    public static bool IsComplete(int coveredM, int routeLengthM, double ratio) =>
        routeLengthM > 0 && coveredM >= routeLengthM * ratio;

    public static TripMetrics Evaluate(TripMeasurement measurement, int routeLengthM, double ratio)
    {
        ArgumentNullException.ThrowIfNull(measurement);
        if (measurement.DistanceM < 0 || measurement.CoveredM < 0)
        {
            throw new DomainException("La medición de la vuelta no es válida.");
        }

        return routeLengthM <= 0
            ? new TripMetrics(measurement.DistanceM, measurement.CoveredM, Completed: false, MidCrossedAt: null)
            : new TripMetrics(
                measurement.DistanceM,
                measurement.CoveredM,
                IsComplete(measurement.CoveredM, routeLengthM, ratio),
                measurement.MidCrossedAt?.ToUniversalTime());
    }
}
