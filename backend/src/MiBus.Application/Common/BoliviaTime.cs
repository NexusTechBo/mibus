namespace MiBus.Application.Common;

public static class BoliviaTime
{
    public const string ZoneId = "America/La_Paz";

    private static readonly TimeZoneInfo Zone = TimeZoneInfo.TryFindSystemTimeZoneById(ZoneId, out var zone)
        ? zone
        : TimeZoneInfo.CreateCustomTimeZone(ZoneId, TimeSpan.FromHours(-4), ZoneId, ZoneId);

    public static DateTimeOffset ToLocal(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, Zone);

    public static DateTimeOffset StartOfDay(DateOnly date)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local)).ToUniversalTime();
    }

    public static DateOnly Today(TimeProvider timeProvider) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), Zone).DateTime);

    public static DateTimeOffset At(DateOnly date, TimeOnly time)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local)).ToUniversalTime();
    }

    public static DateTimeOffset LastOccurrence(DateTimeOffset now, TimeOnly time)
    {
        var today = DateOnly.FromDateTime(ToLocal(now).DateTime);
        var candidate = At(today, time);
        return candidate <= now ? candidate : At(today.AddDays(-1), time);
    }

    public static DateTimeOffset NextOccurrence(DateTimeOffset now, TimeOnly time)
    {
        var today = DateOnly.FromDateTime(ToLocal(now).DateTime);
        var candidate = At(today, time);
        return candidate > now ? candidate : At(today.AddDays(1), time);
    }
}
