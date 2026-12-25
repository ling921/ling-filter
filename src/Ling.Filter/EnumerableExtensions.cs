namespace Ling.Filter;

/// <summary>
/// Provides zero-reflection, expression-compilation-free extension methods on <see cref="IEnumerable{T}"/>
/// for in-memory filtering and pagination (ideal for Native AOT, caching, and specification checks).
/// </summary>
public static class EnumerableExtensions
{
    /// <summary>
    /// Filters an in-memory <paramref name="source"/> sequence using the compiled <see cref="IFilterable{TEntity}.IsMatch"/>
    /// predicate without constructing or compiling LINQ expression trees.
    /// If <paramref name="filter"/> is <see langword="null"/>, returns <paramref name="source"/> unchanged.
    /// </summary>
    /// <typeparam name="TEntity">The element type of the sequence.</typeparam>
    /// <param name="source">The source <see cref="IEnumerable{T}"/> sequence.</param>
    /// <param name="filter">The filter model implementing <see cref="IFilterable{TEntity}"/>, or <see langword="null"/>.</param>
    /// <returns>A filtered <see cref="IEnumerable{T}"/> sequence.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is <see langword="null"/>.</exception>
    public static IEnumerable<TEntity> ApplyFilter<TEntity>(
        this IEnumerable<TEntity> source,
        IFilterable<TEntity>? filter)
    {
        if (source is null)
        {
            throw new ArgumentNullException(nameof(source));
        }

        if (source is IQueryable<TEntity> queryable)
        {
            return filter is null ? queryable : filter.Apply(queryable);
        }

        return filter is null ? source : FilterIterator(source, filter);
    }

    /// <summary>
    /// Applies 1-based pagination (<c>Skip</c> and <c>Take</c>) from <paramref name="paged"/> to an in-memory <paramref name="source"/> sequence.
    /// </summary>
    /// <typeparam name="TEntity">The element type of the sequence.</typeparam>
    /// <param name="source">The source <see cref="IEnumerable{T}"/> sequence.</param>
    /// <param name="paged">The pagination model implementing <see cref="IPagedFilter"/>, or <see langword="null"/>.</param>
    /// <param name="maxPageSize">Optional upper bound to clamp <see cref="IPagedFilter.PageSize"/> when positive.</param>
    /// <returns>The paginated <see cref="IEnumerable{T}"/> sequence.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is <see langword="null"/>.</exception>
    public static IEnumerable<TEntity> ApplyPaging<TEntity>(
        this IEnumerable<TEntity> source,
        IPagedFilter? paged,
        int? maxPageSize = null)
    {
        if (source is null)
        {
            throw new ArgumentNullException(nameof(source));
        }

        if (source is IQueryable<TEntity> queryable)
        {
            return queryable.ApplyPaging(paged, maxPageSize);
        }

        if (paged?.PageSize is not { } pageSize || pageSize <= 0)
        {
            return source;
        }

        if (maxPageSize is { } max && max > 0 && pageSize > max)
        {
            pageSize = max;
        }

        var page = paged.Page is { } p && p > 1 ? p : 1;
        var skipLong = (long)(page - 1) * pageSize;
        var skip = skipLong > int.MaxValue ? int.MaxValue : (int)skipLong;
        if (skip > 0)
        {
            source = source.Skip(skip);
        }

        return source.Take(pageSize);
    }

    private static IEnumerable<TEntity> FilterIterator<TEntity>(
        IEnumerable<TEntity> source,
        IFilterable<TEntity> filter)
    {
        foreach (var item in source)
        {
            if (filter.IsMatch(item))
            {
                yield return item;
            }
        }
    }
}
