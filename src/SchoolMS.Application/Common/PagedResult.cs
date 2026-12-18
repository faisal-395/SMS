namespace SchoolMS.Application.Common;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount);

public sealed record PageRequest(int Page = 0, int PageSize = 25, string? SortBy = null, bool Descending = false)
{
    public int Skip => Math.Max(0, Page) * Math.Clamp(PageSize, 1, 500);
    public int Take => Math.Clamp(PageSize, 1, 500);
}

public static class QueryableExtensions
{
    public static IQueryable<T> Page<T>(this IQueryable<T> query, PageRequest page) => query.Skip(page.Skip).Take(page.Take);
}
