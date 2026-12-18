using MiBus.Domain;
using MiBus.Domain.Alerts;

namespace MiBus.Application.Reports;

public sealed record OperationsWindow(
    DateTimeOffset From,
    DateTimeOffset To,
    Guid? LineId,
    DateTimeOffset Now,
    string TimeZone,
    IReadOnlyList<HeadwayBand> Bands,
    TimeSpan MaxHeadway);

public sealed record TripCounts(int Completed, int Incomplete, int Unmeasured, double Minutes, long DistanceM);

public sealed record DayTrips(DateOnly Date, TripCounts Trips);

public sealed record PeriodTrips(int Shifts, int Buses, int Drivers, double? AvgOutboundMinutes, double? AvgInboundMinutes);

public sealed record BusTrips(Guid BusId, string InternalNumber, string Plate, string LineCode, IReadOnlyList<string> Drivers, TripCounts Trips);

public sealed record DriverTrips(Guid DriverId, string FullName, IReadOnlyList<string> Buses, int Shifts, TripCounts Trips);

public sealed record HeadwayMedian(Guid LineId, string LineCode, Direction Direction, int BandIndex, double MedianMinutes, int Samples);

public sealed record AlertCount(
    DateOnly Date,
    AlertType Type,
    Guid BusId,
    string InternalNumber,
    string Plate,
    string LineCode,
    Guid DriverId,
    string DriverName,
    int Count);

public sealed record OperationsData(
    IReadOnlyList<DayTrips> Days,
    PeriodTrips Period,
    IReadOnlyList<BusTrips> Buses,
    IReadOnlyList<DriverTrips> Drivers,
    IReadOnlyList<HeadwayMedian> Headways,
    double? MedianHeadwayMinutes,
    IReadOnlyList<AlertCount> Alerts);

public interface IOperationsReportQueries
{
    Task<OperationsData> ReadAsync(OperationsWindow window, CancellationToken cancellationToken);
}

public interface IXlsxReportWriter
{
    byte[] Write(OperationsReportResponse report);
}
