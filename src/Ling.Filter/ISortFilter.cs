namespace Ling.Filter;

/// <summary>
/// Defines entity-agnostic dynamic sort parameters (<see cref="SortBy"/> and <see cref="SortDescending"/>)
/// for query DTOs in contract/shared assemblies where the target entity type is not visible.
/// <para>
/// When a <see langword="partial"/> query model implements <see cref="ISortFilter"/> without declaring
/// <see cref="SortBy"/> or <see cref="SortDescending"/>, the <c>Ling.Filter</c> source generator automatically synthesizes them.
/// Non-<see langword="partial"/> models may implement these properties manually.
/// </para>
/// </summary>
public interface ISortFilter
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
}
