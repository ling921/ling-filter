using Ling.Filter.Generators.Infrastructure;

namespace Ling.Filter.Generators.Models;

/// <summary>
/// Value-equatable source generation specification for a <c>[FilterProfile(typeof(TModel), typeof(TEntity))]</c>
/// static partial profile class.
/// </summary>
internal sealed record FilterProfileSpec(
    HierarchyInfo Hierarchy,
    string ModelFullName,
    string ModelSimpleName,
    bool IsModelValueType,
    bool HasSortByProperty,
    bool HasSortDescendingProperty,
    bool ImplementsPagedFilter,
    bool HasRawPageAndPageSizeProperties,
    bool IsRawPageNullable,
    bool IsRawPageSizeNullable,
    EntityTargetSpec Target);
