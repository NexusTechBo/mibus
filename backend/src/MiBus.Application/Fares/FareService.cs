using System.Globalization;
using MiBus.Application.Auditing;
using MiBus.Application.Common;
using MiBus.Application.Identity;
using MiBus.Application.Persistence;
using MiBus.Domain.Fares;
using MiBus.Domain.Zones;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Fares;

public sealed class FareService(IAppDbContext db, IRowLocks rowLocks, ICurrentUser currentUser, TimeProvider timeProvider)
{
    public async Task<PagedResult<FareTableSummaryResponse>> ListAsync(
        Guid? lineId,
        string? q,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var term = RequestErrors.SearchTerm(q);
        var tables = db.FareTables.AsNoTracking();
        if (lineId is { } line)
        {
            tables = tables.Where(t => t.LineId == line);
        }

        var lines = db.Lines.AsNoTracking();
        if (term is not null)
        {
            var code = RequestErrors.CompactCode(term);
            lines = lines.Where(l => l.Code.ToLower().Contains(code) || l.Name.ToLower().Contains(term));
        }

        var result = await (from table in tables
                            join tableLine in lines on table.LineId equals tableLine.Id
                            from publisher in db.Users.AsNoTracking().Where(u => u.Id == table.PublishedBy).DefaultIfEmpty()
                            orderby tableLine.Code, table.Version descending, table.Id
                            select new
                            {
                                table.Id,
                                table.LineId,
                                LineCode = tableLine.Code,
                                table.Version,
                                table.Status,
                                table.EffectiveFrom,
                                SegmentCount = table.Rules.Select(r => new { r.OriginZoneId, r.DestinationZoneId }).Distinct().Count(),
                                PublishedByName = table.Status == FareTableStatus.Draft || publisher == null ? null : publisher.FullName,
                                table.PublishedAt,
                                table.CreatedAt,
                                table.UpdatedAt,
                            })
            .ToPagedResultAsync(page, cancellationToken);

        var schedule = await FareQueries.ScheduleAsync(
            db, [.. result.Items.Select(t => t.LineId).Distinct()], timeProvider.GetUtcNow(), cancellationToken);
        return new PagedResult<FareTableSummaryResponse>(
            [.. result.Items.Select(t =>
            {
                var validity = schedule.ValidityOf(t.Id, t.Status);
                return new FareTableSummaryResponse(
                    t.Id,
                    t.LineId,
                    t.LineCode,
                    t.Version,
                    t.Status,
                    validity.State,
                    t.EffectiveFrom,
                    validity.EffectiveUntil,
                    t.SegmentCount,
                    t.PublishedByName,
                    t.PublishedAt,
                    t.CreatedAt,
                    t.UpdatedAt);
            })],
            result.Total,
            result.Page,
            result.PageSize);
    }

    public async Task<FareTableResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await Tables(tracking: false)
            .Where(t => t.Id == id)
            .Select(t => new { Table = t, RowVersion = EF.Property<uint>(t, ConcurrencyToken.RowVersionProperty) })
            .SingleOrDefaultAsync(cancellationToken);
        return loaded is null ? null : await ToResponseAsync(loaded.Table, loaded.RowVersion, cancellationToken);
    }

    public async Task<FareTableResponse> CreateAsync(CreateFareTableRequest request, CancellationToken cancellationToken)
    {
        if (!await db.Lines.AnyAsync(l => l.Id == request.LineId, cancellationToken))
        {
            throw RequestErrors.Invalid(nameof(CreateFareTableRequest.LineId), "La línea seleccionada no existe.");
        }

        FareTable? source = null;
        if (request.CopyFromId is { } copyFromId)
        {
            source = await Tables(tracking: false).SingleOrDefaultAsync(t => t.Id == copyFromId, cancellationToken)
                ?? throw RequestErrors.Invalid(nameof(CreateFareTableRequest.CopyFromId), "La tarifa a copiar no existe.");
        }

        await EnsureNoDraftAsync(request.LineId, cancellationToken);
        var version = await NextVersionAsync(request.LineId, cancellationToken);
        var draft = source?.CopyAsDraft(request.LineId, version) ?? FareTable.CreateDraft(request.LineId, version);
        db.FareTables.Add(draft);
        await db.SaveChangesAsync(cancellationToken);
        return await ToResponseAsync(draft, db.VersionOf(draft, ConcurrencyToken.RowVersionProperty), cancellationToken);
    }

    public async Task<FareTableResponse?> UpdateAsync(Guid id, UpdateFareTableRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var table = await LockDraftAsync(id, request.RowVersion, cancellationToken);
        if (table is null)
        {
            return null;
        }

        await EnsureActiveZonesAsync(request.Rules, cancellationToken);
        table.Replace(
            request.EffectiveFrom,
            [.. request.Categories.Select(c => new FareCategorySetting(c.Category, c.Calculation, c.DiscountPercent))],
            [.. request.Rules.Select(r => new FareAmount(FareSegment.Between(r.OriginZoneId, r.DestinationZoneId), r.Category, r.AmountCents))]);
        db.Entry(table).Property(t => t.UpdatedAt).IsModified = true;
        await db.SaveVersionedChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await ToResponseAsync(table, db.VersionOf(table, ConcurrencyToken.RowVersionProperty), cancellationToken);
    }

    public async Task<bool> DeleteAsync(Guid id, uint? requestedRowVersion, CancellationToken cancellationToken)
    {
        if (requestedRowVersion is not { } rowVersion || rowVersion == 0)
        {
            throw RequestErrors.Invalid("rowVersion", ConcurrencyRules.MissingVersionMessage);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var table = await LockDraftAsync(id, rowVersion, cancellationToken);
        if (table is null)
        {
            return false;
        }

        db.FareTables.Remove(table);
        await db.SaveVersionedChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<PublishFareTableResponse?> PublishAsync(Guid id, PublishFareTableRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = timeProvider.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var locked = await db.FareTables
            .Where(t => t.Id == id
                && t.Status == FareTableStatus.Draft
                && EF.Property<uint>(t, ConcurrencyToken.RowVersionProperty) == request.RowVersion)
            .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.UpdatedAt, now), cancellationToken);
        if (locked == 0)
        {
            var status = await db.FareTables
                .Where(t => t.Id == id)
                .Select(t => (FareTableStatus?)t.Status)
                .SingleOrDefaultAsync(cancellationToken);
            return status switch
            {
                null => null,
                FareTableStatus.Draft => throw new ConcurrencyConflictException(),
                _ => throw new ConflictException("Esta tarifa ya fue publicada o archivada. Para cambiarla cree un borrador nuevo."),
            };
        }

        var draft = await Tables(tracking: true).SingleAsync(t => t.Id == id, cancellationToken);
        var schedule = await FareQueries.ScheduleAsync(db, [draft.LineId], now, cancellationToken);
        if (schedule.ScheduledOf(draft.LineId) is { } scheduled)
        {
            throw new ConflictException(
                $"La versión {scheduled.Version} ya está programada para regir desde el {LocalDate(scheduled.EffectiveFrom)}. " +
                "Archívela antes de publicar otra tarifa.");
        }

        var zoneIds = draft.ZoneIds().ToList();
        var activeZones = await db.Zones.AsNoTracking()
            .Where(z => zoneIds.Contains(z.Id) && z.Status == ZoneStatus.Active)
            .ToDictionaryAsync(z => z.Id, z => z.Name, cancellationToken);
        draft.PrepareForPublication(activeZones, now);
        await db.SaveChangesAsync(cancellationToken);

        var actor = currentUser.UserId;
        draft.Publish(actor, now);
        db.AuditLogs.Add(AuditTrail.ByUser(
            actor,
            AuditActions.FareTablePublished,
            AuditEntities.FareTable,
            draft.Id,
            await PublicationSnapshotAsync(draft, schedule.CurrentOf(draft.LineId), cancellationToken)));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var response = await ToResponseAsync(draft, db.VersionOf(draft, ConcurrencyToken.RowVersionProperty), cancellationToken);
        return new PublishFareTableResponse(response, response.Warnings);
    }

    public async Task<FareTableResponse?> ArchiveAsync(Guid id, CancellationToken cancellationToken)
    {
        var table = await Tables(tracking: true).SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (table is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        if (table.Status != FareTableStatus.Published || table.EffectiveFrom <= now)
        {
            throw new ConflictException(
                "Solo se puede archivar una tarifa programada que todavía no rige. " +
                "Para cambiar la tarifa vigente publique una versión nueva.");
        }

        table.Archive(now);
        db.AuditLogs.Add(AuditTrail.ByUser(currentUser.UserId, AuditActions.FareTableArchived, AuditEntities.FareTable, table.Id, Snapshot(table)));
        await db.SaveChangesAsync(cancellationToken);
        return await ToResponseAsync(table, db.VersionOf(table, ConcurrencyToken.RowVersionProperty), cancellationToken);
    }

    public static object Snapshot(FareTable table) => new
    {
        version = table.Version,
        lineId = table.LineId,
        effectiveFrom = table.EffectiveFrom,
    };

    public static object PublicationSnapshot(FareTable table, int? previousVersion, IReadOnlyList<GeneralAmountChange> generalChanges) => new
    {
        version = table.Version,
        lineId = table.LineId,
        effectiveFrom = table.EffectiveFrom,
        previousVersion,
        generalChanges,
    };

    public static IReadOnlyList<GeneralAmountChange> GeneralChanges(IReadOnlyCollection<FareRule> before, IReadOnlyCollection<FareRule> after)
    {
        static Dictionary<FareSegment, FareRule> General(IEnumerable<FareRule> rules) =>
            rules.Where(r => r.Category == PassengerCategory.General).ToDictionary(r => r.Segment);

        var previous = General(before);
        var current = General(after);
        return [.. previous.Keys.Union(current.Keys)
            .Select(segment =>
            {
                var old = previous.GetValueOrDefault(segment);
                var updated = current.GetValueOrDefault(segment);
                var named = updated ?? old!;
                return new GeneralAmountChange(
                    named.OriginZoneName ?? string.Empty,
                    named.DestinationZoneName ?? string.Empty,
                    old?.AmountCents,
                    updated?.AmountCents);
            })
            .Where(change => change.BeforeCents != change.AfterCents)
            .OrderBy(change => change.Origin, StringComparer.Ordinal)
            .ThenBy(change => change.Destination, StringComparer.Ordinal)];
    }

    private async Task<object> PublicationSnapshotAsync(FareTable table, PublishedFare? previous, CancellationToken cancellationToken)
    {
        List<FareRule> before = [];
        if (previous is { } previousFare)
        {
            before = await db.FareTables.AsNoTracking()
                .Where(t => t.Id == previousFare.Id)
                .SelectMany(t => t.Rules)
                .Where(r => r.Category == PassengerCategory.General)
                .ToListAsync(cancellationToken);
        }

        return PublicationSnapshot(table, previous?.Version, GeneralChanges(before, [.. table.Rules]));
    }

    private async Task<FareTable?> LockDraftAsync(Guid id, uint rowVersion, CancellationToken cancellationToken)
    {
        await rowLocks.LockFareTableAsync(id, cancellationToken);
        var table = await Tables(tracking: true).SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (table is null)
        {
            return null;
        }

        EnsureDraft(table);
        db.ExpectVersion(table, rowVersion, ConcurrencyToken.RowVersionProperty);
        return table;
    }

    private IQueryable<FareTable> Tables(bool tracking)
    {
        var tables = db.FareTables.Include(t => t.Categories).Include(t => t.Rules);
        return tracking ? tables : tables.AsNoTracking();
    }

    private async Task<FareTableResponse> ToResponseAsync(FareTable table, uint rowVersion, CancellationToken cancellationToken)
    {
        var lineCode = await db.Lines.AsNoTracking()
            .Where(l => l.Id == table.LineId)
            .Select(l => l.Code)
            .SingleAsync(cancellationToken);
        var zoneIds = table.ZoneIds().ToList();
        var zones = await db.Zones.AsNoTracking()
            .Where(z => zoneIds.Contains(z.Id))
            .Select(z => new FareZone(z.Id, z.Name, z.Geometry))
            .ToListAsync(cancellationToken);
        var names = zones.ToDictionary(z => z.Id, z => z.Name);
        var schedule = await FareQueries.ScheduleAsync(db, [table.LineId], timeProvider.GetUtcNow(), cancellationToken);
        var validity = schedule.ValidityOf(table.Id, table.Status);
        string? publishedByName = null;
        if (!table.IsDraft && table.PublishedBy is { } publisherId)
        {
            publishedByName = await db.Users.AsNoTracking()
                .Where(u => u.Id == publisherId)
                .Select(u => u.FullName)
                .SingleOrDefaultAsync(cancellationToken);
        }

        return new FareTableResponse(
            table.Id,
            table.LineId,
            lineCode,
            table.Version,
            table.Status,
            validity.State,
            table.EffectiveFrom,
            validity.EffectiveUntil,
            [.. table.Categories
                .OrderBy(c => c.Category)
                .Select(c => new FareCategoryResponse(c.Category, c.Calculation, c.DiscountPercent))],
            [.. table.Rules
                .Select(r => new FareRuleResponse(
                    r.OriginZoneId,
                    r.OriginZoneName ?? names.GetValueOrDefault(r.OriginZoneId, string.Empty),
                    r.DestinationZoneId,
                    r.DestinationZoneName ?? names.GetValueOrDefault(r.DestinationZoneId, string.Empty),
                    r.Category,
                    r.AmountCents))
                .OrderBy(r => r.OriginZoneName, StringComparer.Ordinal)
                .ThenBy(r => r.DestinationZoneName, StringComparer.Ordinal)
                .ThenBy(r => r.Category)],
            await FareQueries.WarningsAsync(db, table.LineId, zones, cancellationToken),
            table.PublishedBy,
            publishedByName,
            table.PublishedAt,
            table.CreatedAt,
            table.UpdatedAt,
            rowVersion);
    }

    private async Task EnsureActiveZonesAsync(IReadOnlyList<FareRuleInput> rules, CancellationToken cancellationToken)
    {
        var requested = rules.SelectMany(r => new[] { r.OriginZoneId, r.DestinationZoneId }).Distinct().ToList();
        var active = await db.Zones.AsNoTracking()
            .Where(z => requested.Contains(z.Id) && z.Status == ZoneStatus.Active)
            .Select(z => z.Id)
            .ToListAsync(cancellationToken);
        var missing = requested.Except(active).ToHashSet();
        if (missing.Count == 0)
        {
            return;
        }

        var index = rules.ToList().FindIndex(r => missing.Contains(r.OriginZoneId) || missing.Contains(r.DestinationZoneId));
        var field = missing.Contains(rules[index].OriginZoneId) ? "originZoneId" : "destinationZoneId";
        throw RequestErrors.Invalid($"rules[{index}].{field}", "La zona seleccionada no existe o está archivada.");
    }

    private async Task EnsureNoDraftAsync(Guid lineId, CancellationToken cancellationToken)
    {
        if (await db.FareTables.AnyAsync(t => t.LineId == lineId && t.Status == FareTableStatus.Draft, cancellationToken))
        {
            throw new ConflictException(
                "Ya existe un borrador de tarifas para esta línea. Modifíquelo o elimínelo antes de crear otro.");
        }
    }

    private async Task<int> NextVersionAsync(Guid lineId, CancellationToken cancellationToken) =>
        (await db.FareTables
            .Where(t => t.LineId == lineId)
            .MaxAsync(t => (int?)t.Version, cancellationToken) ?? 0) + 1;

    private static void EnsureDraft(FareTable table)
    {
        if (!table.IsDraft)
        {
            throw new ConflictException(
                "Solo se puede modificar o eliminar una tarifa en borrador. Para cambiar una tarifa publicada cree un borrador nuevo.");
        }
    }

    private static string LocalDate(DateTimeOffset value) =>
        BoliviaTime.ToLocal(value).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
}

public sealed record GeneralAmountChange(string Origin, string Destination, int? BeforeCents, int? AfterCents);
