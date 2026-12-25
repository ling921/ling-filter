namespace Ling.Filter;

/// <summary>
/// Defines a strongly-typed dynamic sort contract for <typeparamref name="TEntity"/> supporting both
/// single-field sorting and multi-field sort expressions (for example, <c>"status asc, createdAt desc"</c>,
/// <c>"-createdAt, id"</c>, or constructed via <see cref="SortOrder"/>).
/// <para>
/// Declare the implementing type as <see langword="partial"/> to allow the <c>Ling.Filter</c> source generator
/// to synthesize missing <see cref="SortBy"/> / <see cref="SortDescending"/> properties and a reflection-free,
/// injection-safe <see cref="ApplySort"/> implementation at compile time.
/// </para>
/// </summary>
/// <typeparam name="TEntity">The target entity type being sorted.</typeparam>
public interface ISortable<TEntity> : IQueryModel<TEntity>
{
    /// <summary>
    /// Gets the target sort field name, configured alias, or comma-separated multi-field sort expression
    /// (matched case-insensitively; for example, <c>"createdAt"</c>, <c>"status asc, createdAt desc"</c>, or <c>"-createdAt,id"</c>).
    /// </summary>
    string? SortBy { get; }

    /// <summary>
    /// Gets a value indicating whether sorting should be applied in descending order when <see cref="SortBy"/>
    /// specifies a single field without an explicit direction modifier.
    /// </summary>
    bool SortDescending { get; }

    /// <summary>
    /// Applies the requested sort specification (or configured default sort) onto the specified <paramref name="query"/>.
    /// </summary>
    /// <param name="query">The source <see cref="IQueryable{T}"/> to sort.</param>
    /// <returns>An ordered <see cref="IQueryable{T}"/> if a valid sort field or default sort is matched; otherwise, the original <paramref name="query"/>.</returns>
    /// <exception cref="FormatException">Thrown when <see cref="SortBy"/> contains malformed sort syntax.</exception>
    IQueryable<TEntity> ApplySort(IQueryable<TEntity> query);
}
