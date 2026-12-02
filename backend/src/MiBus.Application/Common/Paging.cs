using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Common;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public readonly record struct PageRequest(int Page, int PageSize)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
    public const int MaxPage = 10_000;

    public int Skip => checked((Page - 1) * PageSize);

    public static PageRequest Create(int? page, int? pageSize)
    {
        var failures = new List<ValidationFailure>();
        var resolvedPage = page ?? 1;
        var resolvedSize = pageSize ?? DefaultPageSize;
        if (resolvedPage is < 1 or > MaxPage)
        {
            failures.Add(new ValidationFailure("page", $"La página debe estar entre 1 y {MaxPage}."));
        }

        if (resolvedSize is < 1 or > MaxPageSize)
        {
            failures.Add(new ValidationFailure("pageSize", $"El tamaño de página debe estar entre 1 y {MaxPageSize}."));
        }

        return failures.Count > 0
            ? throw new ValidationException(failures)
            : new PageRequest(resolvedPage, resolvedSize);
    }
}

public static class PagingExtensions
{
    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(
        this IQueryable<T> orderedQuery,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var total = await orderedQuery.CountAsync(cancellationToken);
        var items = total == 0
            ? []
            : await orderedQuery.Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);
        return new PagedResult<T>(items, total, page.Page, page.PageSize);
    }
}
