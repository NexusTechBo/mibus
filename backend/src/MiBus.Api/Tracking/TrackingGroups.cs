using MiBus.Domain;

namespace MiBus.Api.Tracking;

internal static class TrackingGroups
{
    public static string Line(Guid lineId, Direction direction) =>
        $"line:{lineId:D}:{DirectionSegment(direction)}";

    public static string Tenant(Guid tenantId) => $"tenant:{tenantId:D}";

    public static string TenantLine(Guid tenantId, Guid lineId) => $"tenant:{tenantId:D}:line:{lineId:D}";

    private static string DirectionSegment(Direction direction) => direction switch
    {
        Direction.Outbound => "outbound",
        Direction.Inbound => "inbound",
        _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, null),
    };
}
