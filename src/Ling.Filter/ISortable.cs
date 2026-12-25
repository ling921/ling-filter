namespace Ling.Filter;

/// <summary>
/// Defines a strongly-typed dynamic sort contract for <typeparamref name="TEntity"/> supporting both
/// single-field sorting and multi-field sort expressions (for example, <c>"status asc, createdAt desc"</c>,
/// <c>"-createdAt, id"</c>, or constructed via <see cref="SortOrder"/>).
/// <para>
/// Declare the implementing type as <see langword="partial"/> to allow the <c>Ling.Filter</c> source generator
/// to synthesize missing <see cref="ISortFilter.SortBy"/> / <see cref="ISortFilter.SortDescending"/> properties
/// and a reflection-free, injection-safe <see cref="ApplySort"/> implementation at compile time.
/// </para>
/// </summary>
/// <typeparam name="TEntity">The target entity type being sorted.</typeparam>
public interface ISortable<TEntity> : ISortFilter, IQueryModel<TEntity>
{
    /// <summary>
    /// Applies the requested sort specification (or configured default sort) onto the specified <paramref name="query"/>.
    /// </summary>
    /// <param name="query">The source <see cref="IQueryable{T}"/> to sort.</param>
    /// <returns>An ordered <see cref="IQueryable{T}"/> if a valid sort field or default sort is matched; otherwise, the original <paramref name="query"/>.</returns>
    /// <exception cref="FormatException">Thrown when <see cref="ISortFilter.SortBy"/> contains malformed sort syntax.</exception>
    IQueryable<TEntity> ApplySort(IQueryable<TEntity> query);
}
