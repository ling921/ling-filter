using Ling.Filter.Generators.Infrastructure;

namespace Ling.Filter.Generators.Models;

/// <summary>
/// Top-level value-equatable source generation specification for a partial filter, sortable, or paged query model.
/// </summary>
internal sealed record FilterGenerationSpec(
    HierarchyInfo Hierarchy,
    bool IsReadOnlyStruct,
    bool SupportsInitAccessor,
    bool EmitSortByProperty,
    bool EmitSortDescendingProperty,
    bool EmitPageProperty,
    bool EmitPageSizeProperty,
    EquatableArray<EntityTargetSpec> Targets);
