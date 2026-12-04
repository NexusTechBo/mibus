namespace MiBus.LoadSim;

internal sealed record PositionDto(long Seq, double Lat, double Lng, double AccuracyM, DateTimeOffset RecordedAt, double? SpeedKmh, double? Heading);

internal sealed record PositionBatch(Guid SessionId, IReadOnlyList<PositionDto> Positions);

internal sealed record PositionBatchResult(int Accepted, int Duplicates, int Rejected, long LastSeq);

internal sealed record ShiftLine(Guid Id);

internal sealed record StartedShift(Guid Id, ShiftLine Line);

internal sealed record ActiveShiftInfo(Guid Id);

internal sealed record Assignment(ActiveShiftInfo? ActiveShift);

internal sealed record LineGeometry(IReadOnlyList<double[]> Coordinates);

internal sealed record PublicRoute(string Direction, LineGeometry Geometry);

internal sealed record PublicLine(IReadOnlyList<PublicRoute> Routes);

internal sealed record DriverToken(string Ci, Guid BusId, string Jwt);
