namespace MiBus.Domain.Fares;

public readonly record struct PublishedFare(Guid Id, Guid LineId, int Version, DateTimeOffset EffectiveFrom);

public readonly record struct FareValidity(FareTableState State, DateTimeOffset? EffectiveUntil);

public sealed class FareSchedule
{
    private readonly Dictionary<Guid, FareValidity> _validity = [];
    private readonly Dictionary<Guid, PublishedFare> _current = [];
    private readonly Dictionary<Guid, PublishedFare> _scheduled = [];

    private FareSchedule()
    {
    }

    public static FareSchedule Of(IEnumerable<PublishedFare> published, DateTimeOffset now)
    {
        var schedule = new FareSchedule();
        foreach (var line in published.GroupBy(fare => fare.LineId))
        {
            var ordered = line.OrderBy(fare => fare.EffectiveFrom).ThenBy(fare => fare.Version).ThenBy(fare => fare.Id).ToList();
            var currentIndex = ordered.FindLastIndex(fare => fare.EffectiveFrom <= now);
            for (var index = 0; index < ordered.Count; index++)
            {
                var fare = ordered[index];
                var until = index + 1 < ordered.Count ? ordered[index + 1].EffectiveFrom : (DateTimeOffset?)null;
                var state = index == currentIndex
                    ? FareTableState.Current
                    : index < currentIndex ? FareTableState.Superseded : FareTableState.Scheduled;
                schedule._validity[fare.Id] = new FareValidity(state, until);
                if (state == FareTableState.Current)
                {
                    schedule._current[line.Key] = fare;
                }
                else if (state == FareTableState.Scheduled && !schedule._scheduled.ContainsKey(line.Key))
                {
                    schedule._scheduled[line.Key] = fare;
                }
            }
        }

        return schedule;
    }

    public PublishedFare? CurrentOf(Guid lineId) => _current.TryGetValue(lineId, out var fare) ? fare : null;

    public PublishedFare? ScheduledOf(Guid lineId) => _scheduled.TryGetValue(lineId, out var fare) ? fare : null;

    public FareValidity ValidityOf(Guid id, FareTableStatus status) => status switch
    {
        FareTableStatus.Draft => new FareValidity(FareTableState.Draft, null),
        FareTableStatus.Archived => new FareValidity(FareTableState.Archived, null),
        _ => _validity.TryGetValue(id, out var validity) ? validity : new FareValidity(FareTableState.Superseded, null),
    };

    public bool IsInForceOrScheduled(Guid id) =>
        _validity.TryGetValue(id, out var validity) && validity.State is FareTableState.Current or FareTableState.Scheduled;
}
