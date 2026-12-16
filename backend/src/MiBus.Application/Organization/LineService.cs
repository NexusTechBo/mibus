using MiBus.Application.Common;
using MiBus.Application.Persistence;
using MiBus.Application.Shifts;
using MiBus.Domain.Shifts;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Organization;

public sealed class LineService(IAppDbContext db, IRowLocks rowLocks)
{
    public Task<PagedResult<LineResponse>> ListAsync(
        string? q,
        bool? active,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var term = RequestErrors.SearchTerm(q);
        var lines = db.Lines.AsNoTracking();
        if (term is not null)
        {
            var code = RequestErrors.CompactCode(term);
            lines = lines.Where(l => l.Code.ToLower().Contains(code) || l.Name.ToLower().Contains(term));
        }

        if (active is { } isActive)
        {
            lines = lines.Where(l => l.Active == isActive);
        }

        return lines
            .OrderBy(l => l.Code)
            .ThenBy(l => l.Id)
            .Select(l => new LineResponse(l.Id, l.Code, l.Name, l.Color, l.Active, l.CreatedAt, l.UpdatedAt, EF.Property<uint>(l, ConcurrencyToken.Property)))
            .ToPagedResultAsync(page, cancellationToken);
    }

    public Task<LineResponse?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Lines.AsNoTracking()
            .Where(l => l.Id == id)
            .Select(l => new LineResponse(l.Id, l.Code, l.Name, l.Color, l.Active, l.CreatedAt, l.UpdatedAt, EF.Property<uint>(l, ConcurrencyToken.Property)))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<LineResponse> CreateAsync(CreateLineRequest request, CancellationToken cancellationToken)
    {
        var line = Line.Create(request.Code, request.Name, request.Color);
        db.Lines.Add(line);
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(line, db.VersionOf(line));
    }

    public async Task<LineResponse?> UpdateAsync(Guid id, UpdateLineRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await rowLocks.LockLineAsync(id, cancellationToken);
        var line = await db.Lines.SingleOrDefaultAsync(l => l.Id == id, cancellationToken);
        if (line is null)
        {
            return null;
        }

        db.ExpectVersion(line, request.Version);
        if (line.Active && !request.Active)
        {
            var activeShifts = await db.Shifts.CountAsync(s => s.LineId == id && s.Status == ShiftStatus.Active, cancellationToken);
            if (activeShifts > 0)
            {
                throw ShiftRuleException.LineHasActiveShifts(activeShifts);
            }
        }

        line.Update(request.Code, request.Name, request.Color);
        if (request.Active)
        {
            line.Activate();
        }
        else
        {
            line.Deactivate();
        }

        await db.SaveVersionedChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToResponse(line, db.VersionOf(line));
    }

    private static LineResponse ToResponse(Line line, uint version) =>
        new(line.Id, line.Code, line.Name, line.Color, line.Active, line.CreatedAt, line.UpdatedAt, version);
}
