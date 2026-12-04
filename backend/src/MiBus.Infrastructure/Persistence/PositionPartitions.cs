namespace MiBus.Infrastructure.Persistence;

public static class PositionPartitions
{
    public const string Table = "positions";

    public const string MaintenanceFunction = "app_maintain_positions_partitions";

    public const int InitialMonthsAhead = 2;

    public const int MinMonthsAhead = 1;

    public const int MaxMonthsAhead = 12;

    public const int MinRetentionDays = 90;

    public const int MaxRetentionDays = 3650;
}
