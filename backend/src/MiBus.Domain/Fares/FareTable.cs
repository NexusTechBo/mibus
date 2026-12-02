using MiBus.Domain.Common;

namespace MiBus.Domain.Fares;

public sealed class FareTable : Entity, ITenantOwned
{
    public const int MaxRules = 1000;
    public const int MaxAmountCents = 10_000;
    public const int MinDiscountPercent = 1;
    public const int MaxDiscountPercent = 100;
    public const int MaxScheduleDays = 366;

    private readonly List<FareCategory> _categories = [];
    private readonly List<FareRule> _rules = [];

    private FareTable()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid LineId { get; private set; }

    public int Version { get; private set; }

    public FareTableStatus Status { get; private set; }

    public DateTimeOffset? EffectiveFrom { get; private set; }

    public Guid? PublishedBy { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public IReadOnlyList<FareCategory> Categories => _categories;

    public IReadOnlyList<FareRule> Rules => _rules;

    public bool IsDraft => Status == FareTableStatus.Draft;

    public static FareTable CreateDraft(Guid lineId, int version)
    {
        if (lineId == Guid.Empty)
        {
            throw new DomainException("Seleccione la línea de la tarifa.");
        }

        if (version < 1)
        {
            throw new DomainException("La versión de la tarifa no es válida.");
        }

        var table = new FareTable { LineId = lineId, Version = version, Status = FareTableStatus.Draft };
        table._categories.AddRange(Enum.GetValues<PassengerCategory>().Select(category => FareCategory.For(table, category)));
        return table;
    }

    public FareTable CopyAsDraft(Guid lineId, int version)
    {
        var copy = CreateDraft(lineId, version);
        var settings = _categories.Select(category => category.ToSetting()).ToList();
        var discounted = settings.Where(setting => setting.Calculation == FareCalculation.DiscountPercent).Select(s => s.Category).ToHashSet();
        copy.Replace(
            effectiveFrom: null,
            settings,
            [.. _rules
                .Where(rule => !discounted.Contains(rule.Category))
                .Select(rule => new FareAmount(rule.Segment, rule.Category, rule.AmountCents))]);
        return copy;
    }

    public FareCategory CategoryOf(PassengerCategory category) => _categories.Single(c => c.Category == category);

    public IReadOnlyList<FareSegment> Segments() =>
        [.. _rules.Select(rule => rule.Segment).Distinct().OrderBy(s => s.OriginZoneId).ThenBy(s => s.DestinationZoneId)];

    public IReadOnlySet<Guid> ZoneIds() =>
        _rules.SelectMany(rule => new[] { rule.OriginZoneId, rule.DestinationZoneId }).ToHashSet();

    public void Replace(
        DateTimeOffset? effectiveFrom,
        IReadOnlyCollection<FareCategorySetting> categories,
        IReadOnlyCollection<FareAmount> amounts)
    {
        EnsureDraft();
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(amounts);
        var settings = ResolveSettings(categories);
        var requested = ResolveAmounts(amounts, settings);

        foreach (var category in _categories)
        {
            var setting = settings[category.Category];
            category.Configure(setting.Calculation, setting.DiscountPercent);
        }

        foreach (var rule in _rules.ToList())
        {
            if (requested.TryGetValue((rule.Segment, rule.Category), out var amount))
            {
                rule.SetAmount(amount);
                requested.Remove((rule.Segment, rule.Category));
            }
            else
            {
                _rules.Remove(rule);
            }
        }

        _rules.AddRange(requested.Select(pair => FareRule.For(this, pair.Key.Segment, pair.Key.Category, pair.Value)));
        EffectiveFrom = effectiveFrom?.ToUniversalTime();
    }

    public void PrepareForPublication(IReadOnlyDictionary<Guid, string> activeZoneNames, DateTimeOffset now)
    {
        EnsureDraft();
        ArgumentNullException.ThrowIfNull(activeZoneNames);
        var effectiveFrom = (EffectiveFrom ?? now).ToUniversalTime();
        if (effectiveFrom < now)
        {
            throw new DomainException(
                "La vigencia de la tarifa no puede empezar en el pasado. Indique una fecha futura o déjela vacía para que rija al publicar.");
        }

        if (effectiveFrom > now.AddDays(MaxScheduleDays))
        {
            throw new DomainException($"La tarifa solo se puede programar hasta {MaxScheduleDays} días por adelantado.");
        }

        var segments = Segments();
        if (segments.Count == 0)
        {
            throw new DomainException("Agregue al menos un tramo con su tarifa general antes de publicar.");
        }

        if (ZoneIds().Any(zoneId => !activeZoneNames.ContainsKey(zoneId)))
        {
            throw new DomainException(
                "Un tramo usa una zona que fue archivada o ya no existe. Quite esos tramos del borrador antes de publicar.");
        }

        var general = GeneralAmounts();
        foreach (var segment in segments)
        {
            if (general.GetValueOrDefault(segment) is not > 0)
            {
                throw new DomainException($"El tramo {SegmentText(segment, activeZoneNames)} no tiene tarifa general. Es obligatoria.");
            }
        }

        foreach (var category in _categories.Where(c => c.Category != PassengerCategory.General))
        {
            if (category.IsDiscount && category.DiscountPercent is null)
            {
                throw new DomainException(
                    $"Ingrese el porcentaje de descuento de {PassengerCategoryText.Of(category.Category)} o cámbiela a monto fijo.");
            }

            foreach (var segment in segments)
            {
                var existing = _rules.SingleOrDefault(rule => rule.Category == category.Category && rule.Segment == segment);
                var amount = category.IsDiscount
                    ? FareMoney.ApplyDiscount(general[segment]!.Value, category.DiscountPercent!.Value)
                    : existing?.AmountCents;
                if (existing is null)
                {
                    _rules.Add(FareRule.For(this, segment, category.Category, amount));
                }
                else
                {
                    existing.SetAmount(amount);
                }
            }
        }

        foreach (var rule in _rules)
        {
            rule.CopyZoneNames(activeZoneNames);
        }

        EffectiveFrom = effectiveFrom;
    }

    public void Publish(Guid? publishedBy, DateTimeOffset publishedAt)
    {
        EnsureDraft();
        if (publishedBy == Guid.Empty)
        {
            throw new DomainException("El usuario que publica la tarifa no es válido.");
        }

        if (!IsReadyToPublish())
        {
            throw new DomainException("La tarifa no está lista para publicarse: revise los tramos, sus montos y la vigencia.");
        }

        Status = FareTableStatus.Published;
        PublishedBy = publishedBy;
        PublishedAt = publishedAt.ToUniversalTime();
    }

    public void Archive(DateTimeOffset now)
    {
        if (Status != FareTableStatus.Published || EffectiveFrom is not { } effectiveFrom || effectiveFrom <= now)
        {
            throw new DomainException("Solo se puede archivar una tarifa programada que todavía no rige.");
        }

        Status = FareTableStatus.Archived;
    }

    public IReadOnlyDictionary<FareSegment, int?> GeneralAmounts() =>
        _rules.Where(rule => rule.Category == PassengerCategory.General).ToDictionary(rule => rule.Segment, rule => rule.AmountCents);

    private bool IsReadyToPublish()
    {
        if (EffectiveFrom is null || _rules.Count == 0 || _rules.Any(rule => rule.OriginZoneName is null || rule.DestinationZoneName is null))
        {
            return false;
        }

        var general = GeneralAmounts();
        var categories = Enum.GetValues<PassengerCategory>().Length;
        return Segments().All(segment =>
            general.GetValueOrDefault(segment) is > 0
            && _rules.Count(rule => rule.Segment == segment) == categories);
    }

    private static Dictionary<PassengerCategory, FareCategorySetting> ResolveSettings(IReadOnlyCollection<FareCategorySetting> categories)
    {
        var settings = Enum.GetValues<PassengerCategory>()
            .ToDictionary(category => category, category => new FareCategorySetting(category, FareCalculation.FixedAmount));
        var seen = new HashSet<PassengerCategory>();
        foreach (var setting in categories)
        {
            if (!Enum.IsDefined(setting.Category) || !Enum.IsDefined(setting.Calculation))
            {
                throw new DomainException("La categoría o su forma de cálculo no es válida.");
            }

            if (!seen.Add(setting.Category))
            {
                throw new DomainException($"La categoría {PassengerCategoryText.Of(setting.Category)} está repetida.");
            }

            if (setting.Category == PassengerCategory.General && setting.Calculation != FareCalculation.FixedAmount)
            {
                throw new DomainException("La tarifa general siempre es un monto fijo por tramo.");
            }

            if (setting.Calculation == FareCalculation.FixedAmount && setting.DiscountPercent is not null)
            {
                throw new DomainException(
                    $"{PassengerCategoryText.Of(setting.Category)} usa monto fijo: no envíe un porcentaje de descuento.");
            }

            if (setting.DiscountPercent is < MinDiscountPercent or > MaxDiscountPercent)
            {
                throw new DomainException($"El descuento debe estar entre {MinDiscountPercent} % y {MaxDiscountPercent} %.");
            }

            settings[setting.Category] = setting;
        }

        return settings;
    }

    private static Dictionary<(FareSegment Segment, PassengerCategory Category), int?> ResolveAmounts(
        IReadOnlyCollection<FareAmount> amounts,
        Dictionary<PassengerCategory, FareCategorySetting> settings)
    {
        if (amounts.Count > MaxRules)
        {
            throw new DomainException($"Una tarifa puede tener como máximo {MaxRules} montos.");
        }

        var resolved = new Dictionary<(FareSegment, PassengerCategory), int?>();
        foreach (var amount in amounts)
        {
            if (!Enum.IsDefined(amount.Category))
            {
                throw new DomainException("La categoría del monto no es válida.");
            }

            if (amount.AmountCents is <= 0 or > MaxAmountCents)
            {
                throw new DomainException($"Cada monto debe ser mayor a cero y de hasta Bs {MaxAmountCents / 100}.");
            }

            if (settings[amount.Category].Calculation == FareCalculation.DiscountPercent)
            {
                if (amount.AmountCents is not null)
                {
                    throw new DomainException(
                        $"El monto de {PassengerCategoryText.Of(amount.Category)} se calcula con su porcentaje de descuento: no envíe montos para esa categoría.");
                }

                continue;
            }

            if (!resolved.TryAdd((amount.Segment, amount.Category), amount.AmountCents))
            {
                throw new DomainException(
                    $"Hay un tramo repetido para {PassengerCategoryText.Of(amount.Category)}. El tramo A ↔ B es el mismo que B ↔ A.");
            }
        }

        return resolved;
    }

    private static string SegmentText(FareSegment segment, IReadOnlyDictionary<Guid, string> zoneNames) =>
        segment.IsWithinOneZone
            ? $"dentro de «{zoneNames[segment.OriginZoneId]}»"
            : $"«{zoneNames[segment.OriginZoneId]}» ↔ «{zoneNames[segment.DestinationZoneId]}»";

    private void EnsureDraft()
    {
        if (!IsDraft)
        {
            throw new DomainException("Solo se puede modificar una tarifa en borrador.");
        }
    }
}

public static class PassengerCategoryText
{
    public static string Of(PassengerCategory category) => category switch
    {
        PassengerCategory.General => "General",
        PassengerCategory.Student => "Estudiante",
        PassengerCategory.Senior => "Adulto mayor",
        _ => category.ToString(),
    };
}
