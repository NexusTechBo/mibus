using MiBus.Domain;

namespace MiBus.Api.Tracking;

/// <summary>Nombres de los grupos de SignalR de <see cref="TrackingHub"/>.</summary>
internal static class TrackingGroups
{
    /// <summary>Grupo <c>line:{lineId}:{outbound|inbound}</c> (todo en minúsculas).</summary>
    public static string Line(Guid lineId, Direction direction) =>
        $"line:{lineId:D}:{DirectionSegment(direction)}";

    private static string DirectionSegment(Direction direction) => direction switch
    {
        Direction.Outbound => "outbound",
        Direction.Inbound => "inbound",
        _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, null),
    };
}
