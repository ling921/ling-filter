using Ling.Filter.Generators.Infrastructure;

namespace Ling.Filter.Generators.Models;

/// <summary>
/// Value-equatable generation specification for a single target entity on a filter/sortable model.
/// </summary>
internal sealed record EntityTargetSpec(
    string EntityFullName,
    string EntitySimpleName,
    bool IsEntityValueType,
    bool ImplementsFilterable,
    bool HasUserToExpression,
    bool HasUserApply,
    bool HasUserIsMatch,
    bool HasUserHasActiveFilter,
    bool UseExplicitFilterInterface,
    bool ImplementsSortable,
    bool HasUserApplySort,
    bool ThrowOnUnknownSortField,
    int DefaultLogicValue, // 0 = And, 1 = Or
    EquatableArray<FilterRuleSpec> Rules,
    EquatableArray<FilterGroupSpec> Groups,
    EquatableArray<SortFieldSpec> SortFields,
    EquatableArray<DefaultSortSpec> DefaultSorts);
