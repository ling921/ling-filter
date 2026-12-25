using System.Collections.Immutable;

namespace Ling.Filter;

/// <summary>
/// Metadata name constants shared across <c>Ling.Filter</c> analyzers, code fixes, and source generators.
/// </summary>
internal static class Constants
{
    public const string RepositoryUrl = "https://github.com/ling921/ling-filter";

    public const string RootNamespace = "Ling.Filter";

    public const string IFilterableMetadataName = RootNamespace + ".IFilterable`1";
    public const string ISortableMetadataName = RootNamespace + ".ISortable`1";
    public const string ISortFilterMetadataName = RootNamespace + ".ISortFilter";
    public const string IPagedFilterMetadataName = RootNamespace + ".IPagedFilter";
    public const string ValueRangeMetadataName = RootNamespace + ".ValueRange`1";

    public const string FilterBaseAttributeMetadataName = RootNamespace + ".FilterBaseAttribute";
    public const string FilterProfileAttributeMetadataName = RootNamespace + ".FilterProfileAttribute";
    public const string FilterOptionsAttributeMetadataName = RootNamespace + ".FilterOptionsAttribute";
    public const string FilterIgnoreAttributeMetadataName = RootNamespace + ".FilterIgnoreAttribute";
    public const string FilterFieldAttributeMetadataName = RootNamespace + ".FilterFieldAttribute";
    public const string StringFilterAttributeMetadataName = RootNamespace + ".StringFilterAttribute";
    public const string CompareFilterAttributeMetadataName = RootNamespace + ".CompareFilterAttribute";
    public const string RangeFilterAttributeMetadataName = RootNamespace + ".RangeFilterAttribute";
    public const string DateFilterAttributeMetadataName = RootNamespace + ".DateFilterAttribute";
    public const string MultiFieldFilterAttributeMetadataName = RootNamespace + ".MultiFieldFilterAttribute";
    public const string FilterGroupAttributeMetadataName = RootNamespace + ".FilterGroupAttribute";
    public const string InFilterAttributeMetadataName = RootNamespace + ".InFilterAttribute";
    public const string NotInFilterAttributeMetadataName = RootNamespace + ".NotInFilterAttribute";
    public const string CollectionFilterAttributeMetadataName = RootNamespace + ".CollectionFilterAttribute";
    public const string NullCheckFilterAttributeMetadataName = RootNamespace + ".NullCheckFilterAttribute";
    public const string FlagsFilterAttributeMetadataName = RootNamespace + ".FlagsFilterAttribute";
    public const string CustomFilterAttributeMetadataName = RootNamespace + ".CustomFilterAttribute";
    public const string SortFieldAttributeMetadataName = RootNamespace + ".SortFieldAttribute";
    public const string DefaultSortAttributeMetadataName = RootNamespace + ".DefaultSortAttribute";

    /// <summary>
    /// Mutually exclusive primary filter attributes on a single property.
    /// </summary>
    public static readonly ImmutableHashSet<string> PrimaryFilterAttributeNames = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        FilterFieldAttributeMetadataName,
        StringFilterAttributeMetadataName,
        CompareFilterAttributeMetadataName,
        RangeFilterAttributeMetadataName,
        DateFilterAttributeMetadataName,
        MultiFieldFilterAttributeMetadataName,
        InFilterAttributeMetadataName,
        NotInFilterAttributeMetadataName,
        CollectionFilterAttributeMetadataName,
        NullCheckFilterAttributeMetadataName,
        FlagsFilterAttributeMetadataName);
}
