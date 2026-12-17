using MiBus.Application.Auditing;
using MiBus.Application.Common;
using MiBus.Application.Geography;
using MiBus.Application.Identity;
using MiBus.Application.Persistence;
using MiBus.Domain;
using MiBus.Domain.Routes;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace MiBus.Application.Routes;

public sealed class RouteService(
    IAppDbContext db,
    IRowLocks rowLocks,
    ICurrentUser currentUser,
    RoutePlanner planner,
    RouteWarnings routeWarnings,
    TimeProvider timeProvider)
{
    public Task<PagedResult<RouteSummaryResponse>> ListAsync(
        Guid? lineId,
        Direction? direction,
        RouteStatus? status,
        string? q,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var term = RequestErrors.SearchTerm(q);
        var routes = db.Routes.AsNoTracking();
        if (lineId is { } line)
        {
            routes = routes.Where(r => r.LineId == line);
        }

        if (direction is { } routeDirection)
        {
            routes = routes.Where(r => r.Direction == routeDirection);
        }

        if (status is { } routeStatus)
        {
            routes = routes.Where(r => r.Status == routeStatus);
        }

        var lines = db.Lines.AsNoTracking();
        if (term is not null)
        {
            var code = RequestErrors.CompactCode(term);
            lines = lines.Where(l => l.Code.ToLower().Contains(code) || l.Name.ToLower().Contains(term));
        }

        return (from route in routes
                join routeLine in lines on route.LineId equals routeLine.Id
                from publisher in db.Users.AsNoTracking().Where(u => u.Id == route.PublishedBy).DefaultIfEmpty()
                orderby routeLine.Code, route.Direction descending, route.Version descending, route.Id
                select new RouteSummaryResponse(
                    route.Id,
                    route.LineId,
                    routeLine.Code,
                    route.Direction,
                    route.Version,
                    route.Status,
                    route.LengthM,
                    route.Landmarks.Count,
                    route.Status == RouteStatus.Draft || publisher == null ? null : publisher.FullName,
                    route.PublishedAt,
                    route.CreatedAt,
                    route.UpdatedAt))
            .ToPagedResultAsync(page, cancellationToken);
    }

    public async Task<RouteResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await db.Routes.AsNoTracking()
            .Include(r => r.Landmarks)
            .Where(r => r.Id == id)
            .Select(r => new { Route = r, RowVersion = EF.Property<uint>(r, ConcurrencyToken.RowVersionProperty) })
            .SingleOrDefaultAsync(cancellationToken);
        return loaded is null ? null : await ToResponseAsync(loaded.Route, loaded.RowVersion, cancellationToken);
    }

    public async Task<RouteResponse> CreateAsync(CreateRouteRequest request, CancellationToken cancellationToken)
    {
        if (!await db.Lines.AnyAsync(l => l.Id == request.LineId, cancellationToken))
        {
            throw RequestErrors.Invalid(nameof(CreateRouteRequest.LineId), "La línea seleccionada no existe.");
        }

        var plan = planner.Plan(request.Geometry, request.Landmarks);
        await EnsureNoDraftAsync(request.LineId, request.Direction, cancellationToken);
        var version = await NextVersionAsync(request.LineId, request.Direction, cancellationToken);
        var route = Route.CreateDraft(request.LineId, request.Direction, version, plan.Path, plan.Landmarks);
        db.Routes.Add(route);
        await db.SaveChangesAsync(cancellationToken);
        return await ToResponseAsync(route, RowVersionOf(route), cancellationToken);
    }

    public async Task<RouteResponse?> CreateDraftFromAsync(Guid id, CancellationToken cancellationToken)
    {
        var source = await db.Routes.AsNoTracking()
            .Include(r => r.Landmarks)
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (source is null)
        {
            return null;
        }

        if (source.IsDraft)
        {
            throw new ConflictException("Esta ruta ya es un borrador: modifíquela directamente.");
        }

        await EnsureNoDraftAsync(source.LineId, source.Direction, cancellationToken);
        var draft = source.CopyAsDraft(await NextVersionAsync(source.LineId, source.Direction, cancellationToken));
        db.Routes.Add(draft);
        await db.SaveChangesAsync(cancellationToken);
        return await ToResponseAsync(draft, RowVersionOf(draft), cancellationToken);
    }

    public async Task<RouteResponse?> UpdateAsync(Guid id, UpdateRouteRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var route = await LockDraftAsync(id, request.RowVersion, cancellationToken);
        if (route is null)
        {
            return null;
        }

        var plan = planner.Plan(request.Geometry, request.Landmarks);
        route.ReplacePath(plan.Path, plan.Landmarks);
        db.Entry(route).Property(r => r.UpdatedAt).IsModified = true;
        await db.SaveVersionedChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await ToResponseAsync(route, RowVersionOf(route), cancellationToken);
    }

    public async Task<bool> DeleteAsync(Guid id, uint? requestedRowVersion, CancellationToken cancellationToken)
    {
        if (requestedRowVersion is not { } rowVersion || rowVersion == 0)
        {
            throw RequestErrors.Invalid("rowVersion", ConcurrencyRules.MissingVersionMessage);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var route = await LockDraftAsync(id, rowVersion, cancellationToken);
        if (route is null)
        {
            return false;
        }

        db.Routes.Remove(route);
        await db.SaveVersionedChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<PublishRouteResponse?> PublishAsync(Guid id, PublishRouteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = timeProvider.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var locked = await db.Routes
            .Where(r => r.Id == id
                && r.Status == RouteStatus.Draft
                && EF.Property<uint>(r, ConcurrencyToken.RowVersionProperty) == request.RowVersion)
            .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.UpdatedAt, now), cancellationToken);
        if (locked == 0)
        {
            var status = await db.Routes
                .Where(r => r.Id == id)
                .Select(r => (RouteStatus?)r.Status)
                .SingleOrDefaultAsync(cancellationToken);
            return status switch
            {
                null => null,
                RouteStatus.Draft => throw new ConcurrencyConflictException(),
                _ => throw new ConflictException("Esta ruta ya fue publicada o archivada. Para cambiarla cree un borrador nuevo."),
            };
        }

        var draft = await db.Routes
            .Include(r => r.Landmarks)
            .SingleAsync(r => r.Id == id, cancellationToken);
        var actor = currentUser.UserId;
        var previous = await db.Routes.SingleOrDefaultAsync(
            r => r.Id != draft.Id && r.LineId == draft.LineId && r.Direction == draft.Direction && r.Status == RouteStatus.Published,
            cancellationToken);
        if (previous is not null)
        {
            previous.Archive();
            db.AuditLogs.Add(AuditTrail.ByUser(actor, AuditActions.RouteArchived, AuditEntities.Route, previous.Id, Snapshot(previous)));
            await db.SaveChangesAsync(cancellationToken);
        }

        draft.Publish(actor, now);
        db.AuditLogs.Add(AuditTrail.ByUser(actor, AuditActions.RoutePublished, AuditEntities.Route, draft.Id, Snapshot(draft)));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var response = await ToResponseAsync(draft, RowVersionOf(draft), cancellationToken);
        return new PublishRouteResponse(response, response.Warnings);
    }

    public static object Snapshot(Route route) => new
    {
        version = route.Version,
        lineId = route.LineId,
        direction = route.Direction.ToString(),
        lengthM = route.LengthM,
    };

    private async Task<Route?> LockDraftAsync(Guid id, uint rowVersion, CancellationToken cancellationToken)
    {
        await rowLocks.LockRouteAsync(id, cancellationToken);
        var route = await db.Routes
            .Include(r => r.Landmarks)
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (route is null)
        {
            return null;
        }

        EnsureDraft(route);
        db.ExpectVersion(route, rowVersion, ConcurrencyToken.RowVersionProperty);
        return route;
    }

    private uint RowVersionOf(Route route) => db.VersionOf(route, ConcurrencyToken.RowVersionProperty);

    private async Task<RouteResponse> ToResponseAsync(Route route, uint rowVersion, CancellationToken cancellationToken)
    {
        var lineCode = await db.Lines.AsNoTracking()
            .Where(l => l.Id == route.LineId)
            .Select(l => l.Code)
            .SingleAsync(cancellationToken);
        var opposite = await OppositeGeometryAsync(route, cancellationToken);
        string? publishedByName = null;
        if (!route.IsDraft && route.PublishedBy is { } publisherId)
        {
            publishedByName = await db.Users.AsNoTracking()
                .Where(u => u.Id == publisherId)
                .Select(u => u.FullName)
                .SingleOrDefaultAsync(cancellationToken);
        }

        return new RouteResponse(
            route.Id,
            route.LineId,
            lineCode,
            route.Direction,
            route.Version,
            route.Status,
            route.LengthM,
            GeoJsonGeometry.FromLineString(route.Geometry),
            [.. route.Landmarks
                .OrderBy(l => l.ProgressM)
                .ThenBy(l => l.Name, StringComparer.Ordinal)
                .Select(l => new RouteLandmarkResponse(l.Id, l.Name, GeoJsonGeometry.FromPoint(l.Geometry), l.ProgressM))],
            routeWarnings.For(route.Direction, route.Geometry, opposite),
            route.PublishedBy,
            publishedByName,
            route.PublishedAt,
            route.CreatedAt,
            route.UpdatedAt,
            rowVersion);
    }

    private Task<LineString?> OppositeGeometryAsync(Route route, CancellationToken cancellationToken) =>
        db.Routes.AsNoTracking()
            .Where(r => r.LineId == route.LineId && r.Direction != route.Direction && r.Status != RouteStatus.Archived)
            .OrderBy(r => r.Status == RouteStatus.Published ? 0 : 1)
            .Select(r => (LineString?)r.Geometry)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task EnsureNoDraftAsync(Guid lineId, Direction direction, CancellationToken cancellationToken)
    {
        if (await db.Routes.AnyAsync(
                r => r.LineId == lineId && r.Direction == direction && r.Status == RouteStatus.Draft,
                cancellationToken))
        {
            throw new ConflictException(
                $"Ya existe un borrador de la {DirectionText.Of(direction)} de esta línea. Modifíquelo o elimínelo antes de crear otro.");
        }
    }

    private async Task<int> NextVersionAsync(Guid lineId, Direction direction, CancellationToken cancellationToken) =>
        (await db.Routes
            .Where(r => r.LineId == lineId && r.Direction == direction)
            .MaxAsync(r => (int?)r.Version, cancellationToken) ?? 0) + 1;

    private static void EnsureDraft(Route route)
    {
        if (!route.IsDraft)
        {
            throw new ConflictException(
                "Solo se puede modificar o eliminar una ruta en borrador. Para cambiar una ruta publicada cree un borrador nuevo.");
        }
    }
}

public static class DirectionText
{
    public static string Of(Direction direction) => direction == Direction.Outbound ? "ida" : "vuelta";
}
