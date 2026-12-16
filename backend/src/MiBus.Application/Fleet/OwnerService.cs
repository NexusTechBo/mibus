using MiBus.Application.Common;
using MiBus.Application.Persistence;
using MiBus.Domain.Fleet;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Fleet;

public sealed class OwnerService(IAppDbContext db)
{
    public Task<PagedResult<OwnerResponse>> ListAsync(string? q, PageRequest page, CancellationToken cancellationToken)
    {
        var term = RequestErrors.SearchTerm(q);
        var owners = db.Owners.AsNoTracking();
        if (term is not null)
        {
            var code = RequestErrors.CompactCode(term);
            owners = owners.Where(o => o.FullName.ToLower().Contains(term) || (o.Ci != null && o.Ci.ToLower().Contains(code)));
        }

        return owners
            .OrderBy(o => o.FullName)
            .ThenBy(o => o.Id)
            .Select(o => new OwnerResponse(
                o.Id,
                o.FullName,
                o.Ci,
                o.Phone,
                db.Buses.Count(b => b.OwnerId == o.Id && b.Status != BusStatus.Retired),
                o.CreatedAt,
                o.UpdatedAt,
                EF.Property<uint>(o, ConcurrencyToken.Property)))
            .ToPagedResultAsync(page, cancellationToken);
    }

    public async Task<OwnerDetailResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await db.Owners.AsNoTracking()
            .Where(o => o.Id == id)
            .Select(o => new { Owner = o, Version = EF.Property<uint>(o, ConcurrencyToken.Property) })
            .SingleOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return null;
        }

        var owner = found.Owner;

        var buses = await (
            from bus in db.Buses.AsNoTracking()
            join line in db.Lines on bus.LineId equals line.Id
            where bus.OwnerId == id
            orderby line.Code, bus.InternalNumber, bus.Id
            select new OwnerBusSummary(bus.Id, bus.LineId, line.Code, bus.Plate, bus.InternalNumber, bus.Status))
            .ToListAsync(cancellationToken);

        return new OwnerDetailResponse(owner.Id, owner.FullName, owner.Ci, owner.Phone, buses, owner.CreatedAt, owner.UpdatedAt, found.Version);
    }

    public async Task<OwnerDetailResponse> CreateAsync(SaveOwnerRequest request, CancellationToken cancellationToken)
    {
        var owner = Owner.Create(request.FullName, request.Ci, request.Phone);
        db.Owners.Add(owner);
        await db.SaveChangesAsync(cancellationToken);
        return new OwnerDetailResponse(owner.Id, owner.FullName, owner.Ci, owner.Phone, [], owner.CreatedAt, owner.UpdatedAt, db.VersionOf(owner));
    }

    public async Task<OwnerDetailResponse?> UpdateAsync(Guid id, UpdateOwnerRequest request, CancellationToken cancellationToken)
    {
        var owner = await db.Owners.SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (owner is null)
        {
            return null;
        }

        db.ExpectVersion(owner, request.Version);
        owner.Update(request.FullName, request.Ci, request.Phone);
        await db.SaveVersionedChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var owner = await db.Owners.SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (owner is null)
        {
            return false;
        }

        if (await db.Buses.AnyAsync(b => b.OwnerId == id, cancellationToken))
        {
            throw new ConflictException("El propietario tiene buses registrados (también cuentan los dados de baja) y no se puede eliminar.");
        }

        db.Owners.Remove(owner);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
