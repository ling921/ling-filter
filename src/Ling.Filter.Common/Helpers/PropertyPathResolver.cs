using System.Collections.Immutable;
using Ling.Filter.Extensions;
using Microsoft.CodeAnalysis;

namespace Ling.Filter.Helpers;

/// <summary>
/// Resolves dot-separated entity property paths and convention-based property mappings (including deterministic
/// PascalCase single-reference navigation flattening) against an entity <see cref="ITypeSymbol"/>.
/// </summary>
internal static class PropertyPathResolver
{
    private const int MaxNavigationFlattenDepth = 4;

    private static readonly (string Prefix, int OperatorValue)[] s_prefixConventions =
    [
        ("Min", 3),   // CompareOperator.GreaterThanOrEqual
        ("Start", 3), // CompareOperator.GreaterThanOrEqual
        ("Max", 5),   // CompareOperator.LessThanOrEqual
        ("End", 5),   // CompareOperator.LessThanOrEqual
    ];

    private static readonly (string Suffix, int OperatorValue)[] s_suffixConventions =
    [
        ("From", 3),  // CompareOperator.GreaterThanOrEqual
        ("To", 5),    // CompareOperator.LessThanOrEqual
    ];

    /// <summary>
    /// Attempts to resolve a dot-separated property path (such as <c>"Department.Manager.Name"</c>) starting from <paramref name="rootType"/>.
    /// </summary>
    public static bool TryResolvePath(
        Compilation compilation,
        ITypeSymbol rootType,
        string rawPath,
        out ImmutableArray<ResolvedPropertySegment> segments,
        out string? failureSegment)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            segments = [];
            failureSegment = rawPath;
            return false;
        }

        var parts = rawPath.Split('.');
        var builder = ImmutableArray.CreateBuilder<ResolvedPropertySegment>(parts.Length);
        var currentType = rootType;

        foreach (var rawPart in parts)
        {
            var part = rawPart.Trim();
            if (part.Length == 0)
            {
                segments = [];
                failureSegment = rawPath;
                return false;
            }

            var unwrappedCurrent = currentType.UnwrapNullableValueType(out _);
            var prop = FindAccessibleInstanceProperty(compilation, unwrappedCurrent, part);
            if (prop is null)
            {
                segments = [];
                failureSegment = part;
                return false;
            }

            builder.Add(new ResolvedPropertySegment(
                prop,
                prop.Name,
                prop.Type,
                prop.Type.CanBeNull()));

            currentType = prop.Type;
        }

        segments = builder.ToImmutable();
        failureSegment = null;
        return true;
    }

    /// <summary>
    /// Attempts to resolve an unannotated DTO property by exact name or optional naming conventions
    /// (<c>MinXxx</c>/<c>MaxXxx</c>/<c>StartXxx</c>/<c>EndXxx</c>/<c>XxxFrom</c>/<c>XxxTo</c>, <c>XxxRange</c>,
    /// plural collection names, and PascalCase single-reference navigation flattening).
    /// </summary>
    public static bool TryResolveConventionTarget(
        Compilation compilation,
        ITypeSymbol entityType,
        IPropertySymbol dtoProperty,
        bool autoMapSameName,
        bool enableNamingConventions,
        bool enableNavigationFlattening,
        out ImmutableArray<ResolvedPropertySegment> segments,
        out int? inferredCompareOperator)
    {
        inferredCompareOperator = null;
        var propName = dtoProperty.Name;

        // 1. Exact same-name property on entity (case-insensitive fallback if exact case doesn't match)
        if (autoMapSameName)
        {
            if (TryResolvePath(compilation, entityType, propName, out segments, out _) &&
                !segments[^1].PropertySymbol.HasFilterIgnoreAttribute())
            {
                return true;
            }

            var caseInsensitive = FindAccessibleInstanceProperty(compilation, entityType, propName, ignoreCase: true);
            if (caseInsensitive is not null && !caseInsensitive.HasFilterIgnoreAttribute())
            {
                segments =
                [
                    new ResolvedPropertySegment(
                        caseInsensitive,
                        caseInsensitive.Name,
                        caseInsensitive.Type,
                        caseInsensitive.Type.CanBeNull()),
                ];
                return true;
            }
        }

        if (!enableNamingConventions)
        {
            segments = [];
            return false;
        }

        var isValueRange = dtoProperty.Type.TryGetValueRangeElementType(out _);
        var hasCollectionElement = dtoProperty.Type.TryGetCollectionElementType(out var elementType) && elementType is not null;

        // 2. Direct ValueRange<T> property ending in "Range" (e.g., PriceRange -> Price)
        if (isValueRange &&
            propName.Length > "Range".Length &&
            propName.EndsWith("Range", StringComparison.Ordinal))
        {
            var candidate = propName.Substring(0, propName.Length - "Range".Length);
            if (TryResolvePath(compilation, entityType, candidate, out segments, out _) &&
                !segments[^1].PropertySymbol.HasFilterIgnoreAttribute())
            {
                return true;
            }
        }

        // 3. Direct collection property pluralization (e.g., Statuses -> Status, Ids -> Id, Categories -> Category)
        if (hasCollectionElement)
        {
            foreach (var singularCandidate in GetSingularCandidates(propName))
            {
                if (TryResolvePath(compilation, entityType, singularCandidate, out segments, out _) &&
                    !segments[^1].PropertySymbol.HasFilterIgnoreAttribute() &&
                    !segments[^1].PropertyType.TryGetCollectionElementType(out _) &&
                    elementType!.IsScalarCompatibleWith(segments[^1].PropertyType))
                {
                    return true;
                }
            }
        }

        // 4. Direct prefix conventions: MinAge, StartCreatedAt, MaxPrice, EndCreatedAt
        foreach (var (prefix, opValue) in s_prefixConventions)
        {
            if (propName.Length > prefix.Length &&
                propName.StartsWith(prefix, StringComparison.Ordinal) &&
                char.IsUpper(propName[prefix.Length]))
            {
                var candidate = propName.Substring(prefix.Length);
                if (TryResolvePath(compilation, entityType, candidate, out segments, out _) &&
                    !segments[^1].PropertySymbol.HasFilterIgnoreAttribute())
                {
                    inferredCompareOperator = opValue;
                    return true;
                }
            }
        }

        // 5. Direct suffix conventions: AgeFrom, AgeTo, CreatedAtFrom, CreatedAtTo
        foreach (var (suffix, opValue) in s_suffixConventions)
        {
            if (propName.Length > suffix.Length &&
                propName.EndsWith(suffix, StringComparison.Ordinal))
            {
                var candidate = propName.Substring(0, propName.Length - suffix.Length);
                if (TryResolvePath(compilation, entityType, candidate, out segments, out _) &&
                    !segments[^1].PropertySymbol.HasFilterIgnoreAttribute())
                {
                    inferredCompareOperator = opValue;
                    return true;
                }
            }
        }

        // 6. PascalCase single-reference navigation flattening (strictly after all direct property matches)
        if (enableNavigationFlattening)
        {
            // 6a. Exact flattened navigation path (e.g., CustomerName -> Customer.Name, DepartmentCompanyCountry -> Department.Company.Country)
            if (TryResolveUniqueFlattenedPath(compilation, entityType, propName, out segments))
            {
                return true;
            }

            // 6b. Flattened ValueRange<T> ending in "Range" (e.g., CustomerCreditRange -> Customer.Credit)
            if (isValueRange &&
                propName.Length > "Range".Length &&
                propName.EndsWith("Range", StringComparison.Ordinal))
            {
                var rangeCandidate = propName.Substring(0, propName.Length - "Range".Length);
                if (TryResolveUniqueFlattenedPath(compilation, entityType, rangeCandidate, out segments))
                {
                    return true;
                }
            }

            // 6c. Flattened collection pluralization (e.g., DepartmentIds -> Department.Id)
            if (hasCollectionElement)
            {
                foreach (var singularCandidate in GetSingularCandidates(propName))
                {
                    if (TryResolveUniqueFlattenedPath(compilation, entityType, singularCandidate, out segments) &&
                        !segments[^1].PropertyType.TryGetCollectionElementType(out _) &&
                        elementType!.IsScalarCompatibleWith(segments[^1].PropertyType))
                    {
                        return true;
                    }
                }
            }

            // 6d. Flattened prefix conventions (e.g., MinCustomerAge -> Customer.Age >=)
            foreach (var (prefix, opValue) in s_prefixConventions)
            {
                if (propName.Length > prefix.Length &&
                    propName.StartsWith(prefix, StringComparison.Ordinal) &&
                    char.IsUpper(propName[prefix.Length]))
                {
                    var prefixCandidate = propName.Substring(prefix.Length);
                    if (TryResolveUniqueFlattenedPath(compilation, entityType, prefixCandidate, out segments))
                    {
                        inferredCompareOperator = opValue;
                        return true;
                    }
                }
            }

            // 6e. Flattened suffix conventions (e.g., CustomerCreatedAtFrom -> Customer.CreatedAt >=)
            foreach (var (suffix, opValue) in s_suffixConventions)
            {
                if (propName.Length > suffix.Length &&
                    propName.EndsWith(suffix, StringComparison.Ordinal))
                {
                    var suffixCandidate = propName.Substring(0, propName.Length - suffix.Length);
                    if (TryResolveUniqueFlattenedPath(compilation, entityType, suffixCandidate, out segments))
                    {
                        inferredCompareOperator = opValue;
                        return true;
                    }
                }
            }
        }

        segments = [];
        return false;
    }

    /// <summary>
    /// Determines whether a property on a filter DTO is a built-in control property from
    /// <c>IFilterable&lt;T&gt;</c>, <c>ISortable&lt;T&gt;</c>, or <c>IPagedFilter</c>.
    /// </summary>
    public static bool IsFrameworkControlProperty(
        IPropertySymbol property,
        bool implementsSortable,
        bool implementsPagedFilter,
        bool implementsFilterable = true)
    {
        if (implementsFilterable && property.Name == "HasActiveFilter")
        {
            return true;
        }

        if (implementsSortable && property.Name is "SortBy" or "SortDescending")
        {
            return true;
        }

        if (implementsPagedFilter && property.Name is "Page" or "PageSize")
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Searches <paramref name="typeSymbol"/> and its base types/interfaces for a readable instance property.
    /// </summary>
    public static IPropertySymbol? FindAccessibleInstanceProperty(
        Compilation compilation,
        ITypeSymbol typeSymbol,
        string name,
        bool ignoreCase = false)
    {
        var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        for (var current = typeSymbol as INamedTypeSymbol;
             current is not null && current.SpecialType == SpecialType.None;
             current = current.BaseType)
        {
            foreach (var member in current.GetMembers())
            {
                if (member is IPropertySymbol { IsStatic: false, IsIndexer: false, GetMethod: not null } prop &&
                    string.Equals(prop.Name, name, comparison) &&
                    compilation.IsSymbolAccessibleWithin(prop, compilation.Assembly) &&
                    compilation.IsSymbolAccessibleWithin(prop.GetMethod, compilation.Assembly))
                {
                    return prop;
                }
            }
        }

        if (typeSymbol.TypeKind == TypeKind.Interface && typeSymbol is INamedTypeSymbol ifaceType)
        {
            foreach (var iface in new[] { ifaceType }.Concat(ifaceType.AllInterfaces))
            {
                foreach (var member in iface.GetMembers())
                {
                    if (member is IPropertySymbol { IsStatic: false, IsIndexer: false, GetMethod: not null } prop &&
                        string.Equals(prop.Name, name, comparison))
                    {
                        return prop;
                    }
                }
            }
        }

        return null;
    }

    private static bool TryResolveUniqueFlattenedPath(
        Compilation compilation,
        ITypeSymbol rootEntityType,
        string flatName,
        out ImmutableArray<ResolvedPropertySegment> segments)
    {
        segments = [];
        if (string.IsNullOrEmpty(flatName) || flatName.Length < 2)
        {
            return false;
        }

        var unwrappedRoot = rootEntityType.UnwrapNullableValueType(out _);
        var visitedTypes = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default) { unwrappedRoot };
        var currentChain = new List<ResolvedPropertySegment>(MaxNavigationFlattenDepth);
        ImmutableArray<ResolvedPropertySegment>? uniqueMatch = null;
        var matchCount = 0;

        SearchFlattenedRecursive(
            compilation,
            unwrappedRoot,
            flatName,
            depth: 0,
            visitedTypes,
            currentChain,
            ref uniqueMatch,
            ref matchCount);

        if (matchCount == 1 && uniqueMatch.HasValue)
        {
            segments = uniqueMatch.Value;
            return true;
        }

        return false;
    }

    private static void SearchFlattenedRecursive(
        Compilation compilation,
        ITypeSymbol currentType,
        string remaining,
        int depth,
        HashSet<ITypeSymbol> visitedTypes,
        List<ResolvedPropertySegment> currentChain,
        ref ImmutableArray<ResolvedPropertySegment>? uniqueMatch,
        ref int matchCount)
    {
        if (matchCount > 1)
        {
            return; // Already ambiguous; abort early
        }

        // At depth >= 1 (at least one navigation hop traversed), check for an exact leaf property match
        if (depth >= 1)
        {
            var leafProp = FindAccessibleInstanceProperty(compilation, currentType, remaining, ignoreCase: false);
            if (leafProp is not null && !leafProp.HasFilterIgnoreAttribute() && !IsNavigableComplexObject(leafProp.Type))
            {
                matchCount++;
                if (matchCount > 1)
                {
                    uniqueMatch = null;
                    return;
                }

                var builder = ImmutableArray.CreateBuilder<ResolvedPropertySegment>(currentChain.Count + 1);
                builder.AddRange(currentChain);
                builder.Add(new ResolvedPropertySegment(
                    leafProp,
                    leafProp.Name,
                    leafProp.Type,
                    leafProp.Type.CanBeNull()));
                uniqueMatch = builder.ToImmutable();
            }
        }

        if (depth + 1 >= MaxNavigationFlattenDepth)
        {
            return;
        }

        foreach (var navProp in EnumerateAccessibleInstanceProperties(compilation, currentType))
        {
            var navName = navProp.Name;
            if (remaining.Length <= navName.Length ||
                !remaining.StartsWith(navName, StringComparison.Ordinal))
            {
                continue;
            }

            // Require a clean PascalCase / word-separator boundary after the navigation property name
            var boundaryChar = remaining[navName.Length];
            if (!char.IsUpper(boundaryChar) && boundaryChar != '_' && !char.IsDigit(boundaryChar))
            {
                continue;
            }

            if (!IsNavigableComplexObject(navProp.Type) || navProp.HasFilterIgnoreAttribute())
            {
                continue;
            }

            var unwrappedNavType = navProp.Type.UnwrapNullableValueType(out _);
            if (!visitedTypes.Add(unwrappedNavType))
            {
                continue; // Guard against cyclic entity references
            }

            currentChain.Add(new ResolvedPropertySegment(
                navProp,
                navName,
                navProp.Type,
                navProp.Type.CanBeNull()));

            SearchFlattenedRecursive(
                compilation,
                unwrappedNavType,
                remaining.Substring(navName.Length),
                depth + 1,
                visitedTypes,
                currentChain,
                ref uniqueMatch,
                ref matchCount);

            currentChain.RemoveAt(currentChain.Count - 1);
            visitedTypes.Remove(unwrappedNavType);

            if (matchCount > 1)
            {
                return;
            }
        }
    }

    private static IEnumerable<IPropertySymbol> EnumerateAccessibleInstanceProperties(
        Compilation compilation,
        ITypeSymbol typeSymbol)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (var current = typeSymbol as INamedTypeSymbol;
             current is not null && current.SpecialType == SpecialType.None;
             current = current.BaseType)
        {
            foreach (var member in current.GetMembers())
            {
                if (member is IPropertySymbol { IsStatic: false, IsIndexer: false, GetMethod: not null } prop &&
                    seen.Add(prop.Name) &&
                    compilation.IsSymbolAccessibleWithin(prop, compilation.Assembly) &&
                    compilation.IsSymbolAccessibleWithin(prop.GetMethod, compilation.Assembly))
                {
                    yield return prop;
                }
            }
        }

        if (typeSymbol.TypeKind == TypeKind.Interface && typeSymbol is INamedTypeSymbol ifaceType)
        {
            foreach (var iface in new[] { ifaceType }.Concat(ifaceType.AllInterfaces))
            {
                foreach (var member in iface.GetMembers())
                {
                    if (member is IPropertySymbol { IsStatic: false, IsIndexer: false, GetMethod: not null } prop &&
                        seen.Add(prop.Name))
                    {
                        yield return prop;
                    }
                }
            }
        }
    }

    private static bool IsNavigableComplexObject(ITypeSymbol typeSymbol)
    {
        var unwrapped = typeSymbol.UnwrapNullableValueType(out _);
        if (unwrapped.IsStringType() ||
            unwrapped.SpecialType != SpecialType.None ||
            unwrapped.TypeKind is TypeKind.Enum or TypeKind.Array or TypeKind.Pointer or TypeKind.FunctionPointer or TypeKind.Delegate or TypeKind.Error ||
            unwrapped.IsDateOrTimeType(out _) ||
            unwrapped.TryGetValueRangeElementType(out _) ||
            unwrapped.TryGetCollectionElementType(out _))
        {
            return false;
        }

        var metadataName = unwrapped.GetFullyQualifiedMetadataName();
        if (metadataName is "System.Guid" or "System.TimeSpan")
        {
            return false;
        }

        return unwrapped.TypeKind is TypeKind.Class or TypeKind.Struct or TypeKind.Interface;
    }

    private static IEnumerable<string> GetSingularCandidates(string pluralName)
    {
        if (pluralName.Length > 3 && pluralName.EndsWith("ies", StringComparison.Ordinal))
        {
            yield return pluralName.Substring(0, pluralName.Length - 3) + "y";
        }

        if (pluralName.Length > 2 && pluralName.EndsWith("es", StringComparison.Ordinal))
        {
            yield return pluralName.Substring(0, pluralName.Length - 2);
        }

        if (pluralName.Length > 1 && pluralName.EndsWith("s", StringComparison.Ordinal) &&
            !pluralName.EndsWith("ss", StringComparison.Ordinal))
        {
            yield return pluralName.Substring(0, pluralName.Length - 1);
        }
    }
}
