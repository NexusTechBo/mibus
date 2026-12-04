using MiBus.Infrastructure.Persistence;

namespace MiBus.Worker.Jobs;

public sealed class PartitionJobOptions
{
    public const string Section = "Worker:Partitions";

    public int MonthsAhead { get; set; } = PositionPartitions.InitialMonthsAhead;

    public int RetentionDays { get; set; } = PositionPartitions.MinRetentionDays;

    public TimeOnly RunAtLocal { get; set; } = new(3, 30);

    public bool IsValid =>
        MonthsAhead is >= PositionPartitions.MinMonthsAhead and <= PositionPartitions.MaxMonthsAhead
        && RetentionDays is >= PositionPartitions.MinRetentionDays and <= PositionPartitions.MaxRetentionDays;
}

public sealed class RefreshTokenJobOptions
{
    public const string Section = "Worker:RefreshTokens";

    public TimeOnly RunAtLocal { get; set; } = new(4, 0);

    public int BatchSize { get; set; } = 5000;

    public bool IsValid => BatchSize is >= 1 and <= 50_000;
}
