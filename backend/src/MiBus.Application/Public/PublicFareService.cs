using MiBus.Domain.Fares;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Public;

public sealed class PublicFareService(IPublicDbContext db, TimeProvider timeProvider)
{
    public async Task<PublicLineFaresResponse> FaresOfAsync(Guid lineId, CancellationToken cancellationToken)
    {
        var (current, scheduled) = await PublishedAsync(lineId, cancellationToken);
        var ids = new[] { current?.Id, scheduled?.Id }.OfType<Guid>().ToList();
        var tables = await LoadAsync(ids, cancellationToken);
        return new PublicLineFaresResponse(
            current is { } currentFare ? tables[currentFare.Id].ToResponse(currentFare) : null,
            scheduled is { } scheduledFare ? tables[scheduledFare.Id].ToResponse(scheduledFare) : null);
    }

    public async Task<PublicFareQuoteResponse> QuoteAsync(Guid lineId, PublicFareQuoteQuery query, CancellationToken cancellationToken)
    {
        var (current, _) = await PublishedAsync(lineId, cancellationToken);
        if (current is not { } fare)
        {
            return new PublicFareQuoteResponse(null, null, null, null, []);
        }

        var table = (await LoadAsync([fare.Id], cancellationToken))[fare.Id];
        var zoneIds = table.ZoneNames.Keys.ToList();
        var origin = await ZoneAtAsync(query.FromLat!.Value, query.FromLng!.Value, zoneIds, cancellationToken);
        Guid? destination = query is { ToLat: { } toLat, ToLng: { } toLng }
            ? await ZoneAtAsync(toLat, toLng, zoneIds, cancellationToken)
            : null;

        PublicFareSegmentResponse? segment = null;
        IReadOnlyList<PublicFareSegmentResponse> segments = [];
        if (origin is { } from && destination is { } to)
        {
            segment = table.Segment(FareSegment.Between(from, to), from);
        }
        else if (origin is { } onlyFrom && query.ToLat is null)
        {
            segments = table.SegmentsFrom(onlyFrom);
        }

        return new PublicFareQuoteResponse(
            fare.Version,
            origin is { } originId ? table.Zone(originId) : null,
            destination is { } destinationId ? table.Zone(destinationId) : null,
            segment,
            segments);
    }

    private async Task<Guid?> ZoneAtAsync(double latitude, double longitude, IReadOnlyCollection<Guid> zoneIds, CancellationToken cancellationToken)
    {
        var hits = await db.FindZonesAtAsync(latitude, longitude, zoneIds, cancellationToken);
        return hits.Count > 0 ? hits[0].ZoneId : null;
    }

    private async Task<(PublishedFare? Current, PublishedFare? Scheduled)> PublishedAsync(Guid lineId, CancellationToken cancellationToken)
    {
        var published = await db.FareTables
            .Where(t => t.LineId == lineId && t.Status == FareTableStatus.Published && t.EffectiveFrom != null)
            .Select(t => new { t.Id, t.Version, EffectiveFrom = t.EffectiveFrom!.Value })
            .ToListAsync(cancellationToken);
        var schedule = FareSchedule.Of(
            published.Select(t => new PublishedFare(t.Id, lineId, t.Version, t.EffectiveFrom)),
            timeProvider.GetUtcNow());
        return (schedule.CurrentOf(lineId), schedule.ScheduledOf(lineId));
    }

    private async Task<Dictionary<Guid, LoadedTable>> LoadAsync(List<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var categories = (await db.FareCategories
                .Where(c => ids.Contains(c.FareTableId))
                .Select(c => new { c.FareTableId, c.Category, c.Calculation, c.DiscountPercent })
                .ToListAsync(cancellationToken))
            .ToLookup(c => c.FareTableId, c => new PublicFareCategoryResponse(c.Category, c.Calculation, c.DiscountPercent));
        var rules = (await db.FareRules
                .Where(r => ids.Contains(r.FareTableId))
                .Select(r => new
                {
                    r.FareTableId,
                    r.OriginZoneId,
                    r.DestinationZoneId,
                    r.OriginZoneName,
                    r.DestinationZoneName,
                    r.Category,
                    r.AmountCents,
                })
                .ToListAsync(cancellationToken))
            .ToLookup(r => r.FareTableId);

        return ids.ToDictionary(id => id, id =>
        {
            var tableRules = rules[id].ToList();
            var names = new Dictionary<Guid, string>();
            var amounts = new Dictionary<FareSegment, Dictionary<PassengerCategory, int?>>();
            foreach (var rule in tableRules)
            {
                names[rule.OriginZoneId] = rule.OriginZoneName ?? string.Empty;
                names[rule.DestinationZoneId] = rule.DestinationZoneName ?? string.Empty;
                var segment = FareSegment.Between(rule.OriginZoneId, rule.DestinationZoneId);
                if (!amounts.TryGetValue(segment, out var byCategory))
                {
                    byCategory = [];
                    amounts[segment] = byCategory;
                }

                byCategory[rule.Category] = rule.AmountCents;
            }

            return new LoadedTable(
                [.. categories[id].OrderBy(c => c.Category)],
                names,
                amounts);
        });
    }

    private sealed record LoadedTable(
        IReadOnlyList<PublicFareCategoryResponse> Categories,
        IReadOnlyDictionary<Guid, string> ZoneNames,
        IReadOnlyDictionary<FareSegment, Dictionary<PassengerCategory, int?>> Amounts)
    {
        public PublicZoneResponse Zone(Guid id) => new(id, ZoneNames[id]);

        public PublicFareTableResponse ToResponse(PublishedFare fare) => new(
            fare.Version,
            fare.EffectiveFrom,
            Categories,
            [.. Amounts.Keys
                .Select(segment => Segment(segment, OrderedOrigin(segment))!)
                .OrderBy(s => s.OriginZone.Name, StringComparer.Ordinal)
                .ThenBy(s => s.OriginZone.Id == s.DestinationZone.Id ? 0 : 1)
                .ThenBy(s => s.DestinationZone.Name, StringComparer.Ordinal)]);

        public IReadOnlyList<PublicFareSegmentResponse> SegmentsFrom(Guid originZoneId) =>
            [.. Amounts.Keys
                .Where(segment => segment.Touches(originZoneId))
                .Select(segment => Segment(segment, originZoneId)!)
                .OrderBy(s => s.OriginZone.Id == s.DestinationZone.Id ? 0 : 1)
                .ThenBy(s => s.DestinationZone.Name, StringComparer.Ordinal)];

        public PublicFareSegmentResponse? Segment(FareSegment segment, Guid originZoneId)
        {
            if (!Amounts.TryGetValue(segment, out var byCategory)
                || byCategory.GetValueOrDefault(PassengerCategory.General) is not { } general)
            {
                return null;
            }

            var destinationZoneId = segment.OriginZoneId == originZoneId ? segment.DestinationZoneId : segment.OriginZoneId;
            return new PublicFareSegmentResponse(
                Zone(originZoneId),
                Zone(destinationZoneId),
                new PublicFareAmountsResponse(
                    general,
                    byCategory.GetValueOrDefault(PassengerCategory.Student),
                    byCategory.GetValueOrDefault(PassengerCategory.Senior)));
        }

        private Guid OrderedOrigin(FareSegment segment) =>
            string.CompareOrdinal(ZoneNames[segment.OriginZoneId], ZoneNames[segment.DestinationZoneId]) <= 0
                ? segment.OriginZoneId
                : segment.DestinationZoneId;
    }
}
