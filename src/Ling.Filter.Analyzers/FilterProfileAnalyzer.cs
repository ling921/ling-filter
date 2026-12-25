using System.Collections.Concurrent;
using System.Collections.Immutable;
using Ling.Filter.Analyzers.Diagnostics;
using Ling.Filter.Extensions;
using Ling.Filter.Helpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Ling.Filter.Analyzers;

/// <summary>
/// Analyzes <c>[FilterProfile(typeof(TModel), typeof(TEntity))]</c> classes for declaration requirements (<c>LF0001</c>),
/// duplicate <c>(Model, Entity)</c> profiles across the compilation (<c>LF0011</c>), class-level <c>Member</c> overrides (<c>LF0012</c>),
/// and full cross-assembly property, attribute, and sort target validation (<c>LF0002</c>–<c>LF0005</c>, <c>LF0007</c>–<c>LF0010</c>).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FilterProfileAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [
        DiagnosticDescriptors.FilterTypeMustBePartial,
        DiagnosticDescriptors.TargetPropertyPathNotFound,
        DiagnosticDescriptors.AttributeIncompatibleWithPropertyType,
        DiagnosticDescriptors.FilterAndTargetTypesIncompatible,
        DiagnosticDescriptors.UnmappedFilterProperty,
        DiagnosticDescriptors.InvalidCollectionFilterTarget,
        DiagnosticDescriptors.ConflictingFilterAttributes,
        DiagnosticDescriptors.EmptyMultiFieldFilter,
        DiagnosticDescriptors.InvalidSortTargetType,
        DiagnosticDescriptors.DuplicateFilterProfile,
        DiagnosticDescriptors.InvalidFilterProfileMember,
    ];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var registeredProfiles = new ConcurrentBag<(INamedTypeSymbol Profile, INamedTypeSymbol Model, INamedTypeSymbol Entity, Location Location)>();

            compilationContext.RegisterSymbolAction(
                symbolContext => AnalyzeProfileSymbol(symbolContext, registeredProfiles),
                SymbolKind.NamedType);

            compilationContext.RegisterCompilationEndAction(endContext =>
            {
                ReportDuplicateProfiles(endContext, registeredProfiles);
            });
        });
    }

    private static void AnalyzeProfileSymbol(
        SymbolAnalysisContext context,
        ConcurrentBag<(INamedTypeSymbol Profile, INamedTypeSymbol Model, INamedTypeSymbol Entity, Location Location)> registeredProfiles)
    {
        if (context.Symbol is not INamedTypeSymbol profileSymbol ||
            profileSymbol.IsErrorType() ||
            profileSymbol.TypeKind != TypeKind.Class)
        {
            return;
        }

        if (!profileSymbol.TryGetFilterProfileTypes(out var modelType, out var entityType, out var profileAttr) ||
            modelType is null ||
            entityType is null ||
            profileAttr is null)
        {
            return;
        }

        var profileLocation = profileSymbol.Locations.FirstOrDefault() ?? Location.None;
        var attrLocation = profileAttr.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken).GetLocation()
                           ?? profileLocation;

        registeredProfiles.Add((profileSymbol, modelType, entityType, attrLocation));

        // 1. LF0001: Profile class must be static, partial, and non-generic
        if (!profileSymbol.IsStatic)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.FilterTypeMustBePartial,
                profileLocation,
                $"[FilterProfile] class '{profileSymbol.Name}' must be declared static partial"));
        }
        else if (!profileSymbol.IsSupportedPartialHierarchy(out var reason))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.FilterTypeMustBePartial,
                profileLocation,
                reason));
        }

        // 2. Read [FilterOptions]
        var autoMapSameName = true;
        var enableNamingConventions = true;
        var enableNavigationFlattening = true;
        var defaultStringMode = 0;
        var warnOnUnmapped = true;

        var modelDisplay = modelType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        var entityDisplay = entityType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        var modelProperties = CollectPublicReadableProperties(context.Compilation, modelType);

        var ignoredMembers = new HashSet<string>(StringComparer.Ordinal);
        var memberPrimaryOverrides = new Dictionary<string, List<(string MetaName, AttributeData Data, Location Location)>>(StringComparer.Ordinal);

        // 3. Validate class-level attributes on the Profile
        foreach (var attr in profileSymbol.GetAttributes())
        {
            var metaName = attr.AttributeClass?.GetFullyQualifiedMetadataName();
            if (metaName is null || metaName == Constants.FilterProfileAttributeMetadataName)
            {
                continue;
            }

            var loc = attr.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken).GetLocation()
                      ?? profileLocation;

            if (metaName == Constants.FilterOptionsAttributeMetadataName)
            {
                autoMapSameName = attr.GetNamedValue("AutoMapSameNameProperties", true);
                enableNamingConventions = attr.GetNamedValue("EnableNamingConventions", true);
                enableNavigationFlattening = attr.GetNamedValue("EnableNavigationFlattening", true);
                defaultStringMode = attr.GetEnumIntValue("DefaultStringMode", 0);
                warnOnUnmapped = attr.GetNamedValue("WarnOnUnmappedProperties", true);
                continue;
            }

            if (metaName is Constants.DefaultSortAttributeMetadataName or Constants.SortFieldAttributeMetadataName)
            {
                var targetPath = metaName == Constants.DefaultSortAttributeMetadataName
                    ? attr.GetStringValue("Target", fallbackCtorIndex: 0)
                    : attr.GetStringValue("Target", fallbackCtorIndex: 1) ?? attr.GetStringValue("Name", fallbackCtorIndex: 0);

                if (!string.IsNullOrWhiteSpace(targetPath))
                {
                    ValidateSortTarget(context.Compilation, context.ReportDiagnostic, loc, targetPath!, entityType, entityDisplay);
                }

                continue;
            }

            if (metaName == Constants.FilterIgnoreAttributeMetadataName)
            {
                var memberName = attr.GetStringValue("Member", fallbackCtorIndex: 0);
                if (string.IsNullOrWhiteSpace(memberName))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        DiagnosticDescriptors.InvalidFilterProfileMember,
                        loc,
                        "FilterIgnoreAttribute",
                        $"must specify a property name on '{modelDisplay}' when applied to a [FilterProfile] class"));
                }
                else if (!modelProperties.ContainsKey(memberName!))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        DiagnosticDescriptors.InvalidFilterProfileMember,
                        loc,
                        "FilterIgnoreAttribute",
                        $"member '{memberName}' was not found as a public readable property on '{modelDisplay}'"));
                }
                else
                {
                    ignoredMembers.Add(memberName!);
                }

                continue;
            }

            if (metaName == Constants.FilterGroupAttributeMetadataName)
            {
                var memberName = attr.GetStringValue("Member");
                if (memberName is not null)
                {
                    if (string.IsNullOrWhiteSpace(memberName) || !modelProperties.ContainsKey(memberName))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            DiagnosticDescriptors.InvalidFilterProfileMember,
                            loc,
                            "FilterGroupAttribute",
                            $"member '{memberName}' was not found as a public readable property on '{modelDisplay}'"));
                    }
                }

                continue;
            }

            if (Constants.PrimaryFilterAttributeNames.Contains(metaName))
            {
                var attrShortName = attr.AttributeClass?.Name ?? metaName;
                var memberName = attr.GetStringValue("Member");
                if (string.IsNullOrWhiteSpace(memberName))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        DiagnosticDescriptors.InvalidFilterProfileMember,
                        loc,
                        attrShortName,
                        $"must specify Member = nameof({modelDisplay}.PropertyName) when applied to a [FilterProfile] class"));
                    continue;
                }

                if (!modelProperties.ContainsKey(memberName!))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        DiagnosticDescriptors.InvalidFilterProfileMember,
                        loc,
                        attrShortName,
                        $"member '{memberName}' was not found as a public readable property on '{modelDisplay}'"));
                    continue;
                }

                if (!memberPrimaryOverrides.TryGetValue(memberName!, out var list))
                {
                    list = new List<(string, AttributeData, Location)>(1);
                    memberPrimaryOverrides[memberName!] = list;
                }

                list.Add((metaName, attr, loc));
            }
        }

        // 4. Validate Profile-level overrides for conflicts, DTO type compatibility, and entity target paths
        foreach (var kvp in memberPrimaryOverrides)
        {
            var memberName = kvp.Key;
            var overrides = kvp.Value;
            var propSymbol = modelProperties[memberName];

            if (ignoredMembers.Contains(memberName))
            {
                var names = new List<string> { "FilterIgnoreAttribute" };
                names.AddRange(overrides.Select(static o => o.Data.AttributeClass?.Name ?? o.MetaName));
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.ConflictingFilterAttributes,
                    overrides[0].Location,
                    memberName,
                    string.Join(", ", names)));
                continue;
            }

            if (overrides.Count > 1)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.ConflictingFilterAttributes,
                    overrides[1].Location,
                    memberName,
                    string.Join(", ", overrides.Select(static o => o.Data.AttributeClass?.Name ?? o.MetaName))));
                continue;
            }

            var (metaName, attrData, loc) = overrides[0];
            if (!FilterPropertyAttributeAnalyzer.ValidateDtoPropertyTypeForAttribute(
                    context.ReportDiagnostic, loc, propSymbol, metaName, attrData))
            {
                continue;
            }

            FilterPropertyAttributeAnalyzer.ValidateAttributeAgainstEntity(
                context.Compilation,
                context.ReportDiagnostic,
                loc,
                propSymbol,
                metaName,
                attrData,
                entityType,
                enableNavigationFlattening);
        }

        // 5. Validate non-overridden properties on TModel (both DTO-annotated and convention-based)
        var implementsSortFilter = modelType.AllInterfaces.Any(static i => i.GetFullyQualifiedMetadataName() == Constants.ISortFilterMetadataName);
        var implementsPaged = modelType.AllInterfaces.Any(static i => i.GetFullyQualifiedMetadataName() == Constants.IPagedFilterMetadataName);
        var hasSortBy = implementsSortFilter ||
                        modelProperties.Values.Any(static p => p.Name == "SortBy" && p.Type.IsStringType());
        var hasRawPaging = !implementsPaged &&
                           modelProperties.Values.Any(static p => p.Name == "Page" && p.Type.UnwrapNullableValueType(out _).SpecialType == SpecialType.System_Int32) &&
                           modelProperties.Values.Any(static p => p.Name == "PageSize" && p.Type.UnwrapNullableValueType(out _).SpecialType == SpecialType.System_Int32);

        foreach (var propSymbol in modelProperties.Values)
        {
            if (ignoredMembers.Contains(propSymbol.Name) || memberPrimaryOverrides.ContainsKey(propSymbol.Name))
            {
                continue;
            }

            var propAttrs = propSymbol.GetEffectivePropertyAttributes();
            var hasIgnore = propAttrs.Any(static a => a.AttributeClass?.GetFullyQualifiedMetadataName() == Constants.FilterIgnoreAttributeMetadataName);
            if (hasIgnore)
            {
                continue;
            }

            var primaryDtoAttrs = propAttrs
                .Where(static a => a.AttributeClass?.GetFullyQualifiedMetadataName() is { } n && Constants.PrimaryFilterAttributeNames.Contains(n))
                .ToList();

            if (primaryDtoAttrs.Count == 1)
            {
                var dtoAttr = primaryDtoAttrs[0];
                var dtoAttrMeta = dtoAttr.AttributeClass!.GetFullyQualifiedMetadataName();
                if (FilterPropertyAttributeAnalyzer.ValidateDtoPropertyTypeForAttribute(
                        context.ReportDiagnostic, profileLocation, propSymbol, dtoAttrMeta, dtoAttr))
                {
                    FilterPropertyAttributeAnalyzer.ValidateAttributeAgainstEntity(
                        context.Compilation,
                        context.ReportDiagnostic,
                        profileLocation,
                        propSymbol,
                        dtoAttrMeta,
                        dtoAttr,
                        entityType,
                        enableNavigationFlattening);
                }

                continue;
            }

            if (primaryDtoAttrs.Count > 1)
            {
                continue;
            }

            if (PropertyPathResolver.IsFrameworkControlProperty(propSymbol, hasSortBy, implementsPaged || hasRawPaging) ||
                propAttrs.Any(static a => a.AttributeClass?.GetFullyQualifiedMetadataName() == Constants.SortFieldAttributeMetadataName))
            {
                continue;
            }

            if (!PropertyPathResolver.TryResolveConventionTarget(
                    context.Compilation,
                    entityType,
                    propSymbol,
                    autoMapSameName,
                    enableNamingConventions,
                    enableNavigationFlattening,
                    out var segments,
                    out var inferredOp))
            {
                if (warnOnUnmapped && (autoMapSameName || enableNamingConventions))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        DiagnosticDescriptors.UnmappedFilterProperty,
                        profileLocation,
                        $"{modelDisplay}.{propSymbol.Name}",
                        entityDisplay));
                }

                continue;
            }

            ValidateConventionCompatibility(
                context.ReportDiagnostic,
                profileLocation,
                propSymbol,
                segments,
                inferredOp,
                defaultStringMode);
        }
    }

    private static void ReportDuplicateProfiles(
        CompilationAnalysisContext endContext,
        ConcurrentBag<(INamedTypeSymbol Profile, INamedTypeSymbol Model, INamedTypeSymbol Entity, Location Location)> registeredProfiles)
    {
        var entries = registeredProfiles.ToArray();
        if (entries.Length < 2)
        {
            return;
        }

        var groups = new List<List<(INamedTypeSymbol Profile, INamedTypeSymbol Model, INamedTypeSymbol Entity, Location Location)>>();
        foreach (var entry in entries)
        {
            var matched = groups.FirstOrDefault(g =>
                SymbolEqualityComparer.Default.Equals(g[0].Model, entry.Model) &&
                SymbolEqualityComparer.Default.Equals(g[0].Entity, entry.Entity));

            if (matched is not null)
            {
                matched.Add(entry);
            }
            else
            {
                groups.Add([entry]);
            }
        }

        foreach (var group in groups)
        {
            if (group.Count <= 1)
            {
                continue;
            }

            // Deduplicate partial declarations of the exact same profile symbol
            var distinctProfiles = group
                .GroupBy(static x => x.Profile, SymbolEqualityComparer.Default)
                .Select(static g => g.First())
                .ToArray();

            if (distinctProfiles.Length <= 1)
            {
                continue;
            }

            var modelDisplay = distinctProfiles[0].Model.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
            var entityDisplay = distinctProfiles[0].Entity.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

            for (var i = 0; i < distinctProfiles.Length; i++)
            {
                var current = distinctProfiles[i];
                var others = string.Join(", ", distinctProfiles
                    .Where((_, idx) => idx != i)
                    .Select(static p => p.Profile.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));

                endContext.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.DuplicateFilterProfile,
                    current.Location,
                    modelDisplay,
                    entityDisplay,
                    others));
            }
        }
    }

    private static void ValidateSortTarget(
        Compilation compilation,
        Action<Diagnostic> reportDiagnostic,
        Location location,
        string targetPath,
        ITypeSymbol entityType,
        string entityDisplay)
    {
        if (!PropertyPathResolver.TryResolvePath(compilation, entityType, targetPath, out var segments, out var failed))
        {
            reportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.TargetPropertyPathNotFound,
                location,
                targetPath,
                entityDisplay,
                failed ?? targetPath));
            return;
        }

        var leafType = segments[^1].PropertyType;
        if (!leafType.IsSortablePropertyType())
        {
            reportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.InvalidSortTargetType,
                location,
                targetPath,
                leafType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                entityDisplay));
        }
    }

    private static Dictionary<string, IPropertySymbol> CollectPublicReadableProperties(
        Compilation compilation,
        INamedTypeSymbol modelType)
    {
        var typeChain = new Stack<INamedTypeSymbol>();
        for (var current = modelType; current is not null && current.SpecialType == SpecialType.None; current = current.BaseType)
        {
            typeChain.Push(current);
        }

        var map = new Dictionary<string, IPropertySymbol>(StringComparer.Ordinal);
        while (typeChain.Count > 0)
        {
            var current = typeChain.Pop();
            foreach (var member in current.GetMembers())
            {
                if (member is IPropertySymbol
                    {
                        IsStatic: false,
                        IsIndexer: false,
                        GetMethod: not null,
                        DeclaredAccessibility: Accessibility.Public,
                        ExplicitInterfaceImplementations.Length: 0,
                    } prop &&
                    !prop.IsErrorType() &&
                    compilation.IsSymbolAccessibleWithin(prop, compilation.Assembly))
                {
                    map[prop.Name] = prop;
                }
            }
        }

        return map;
    }

    private static void ValidateConventionCompatibility(
        Action<Diagnostic> reportDiagnostic,
        Location location,
        IPropertySymbol propSymbol,
        ImmutableArray<ResolvedPropertySegment> segments,
        int? inferredOperator,
        int defaultStringMode)
    {
        var leaf = segments[^1];
        var targetPath = string.Join(".", segments.Select(static s => s.Name));
        var targetType = leaf.PropertyType;

        if (propSymbol.Type.TryGetValueRangeElementType(out var rangeElem) && rangeElem is not null)
        {
            if (!rangeElem.IsScalarCompatibleWith(targetType) || !targetType.SupportsRelationalOperators())
            {
                reportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.FilterAndTargetTypesIncompatible,
                    location,
                    propSymbol.Name,
                    propSymbol.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                    targetPath,
                    targetType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                    "ValueRange element type must match a comparable target property"));
            }

            return;
        }

        if (propSymbol.Type.TryGetCollectionElementType(out var collElem) && collElem is not null &&
            !targetType.TryGetCollectionElementType(out _))
        {
            if (!collElem.IsScalarCompatibleWith(targetType))
            {
                reportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.FilterAndTargetTypesIncompatible,
                    location,
                    propSymbol.Name,
                    propSymbol.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                    targetPath,
                    targetType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                    "collection element type is incompatible with the target scalar property"));
            }

            return;
        }

        if (propSymbol.Type.IsStringType())
        {
            if (!targetType.IsStringType())
            {
                reportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.FilterAndTargetTypesIncompatible,
                    location,
                    propSymbol.Name,
                    "string",
                    targetPath,
                    targetType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                    defaultStringMode is 0 or 1
                        ? "string property cannot be compared to a non-string target"
                        : "string matching requires a string target property"));
            }

            return;
        }

        if (propSymbol.Type.ImplementsFilterableFor(targetType))
        {
            return;
        }

        if (!propSymbol.Type.IsScalarCompatibleWith(targetType))
        {
            reportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.FilterAndTargetTypesIncompatible,
                location,
                propSymbol.Name,
                propSymbol.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                targetPath,
                targetType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                "types are not comparable"));
            return;
        }

        if (inferredOperator is 2 or 3 or 4 or 5 && !targetType.SupportsRelationalOperators())
        {
            reportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.FilterAndTargetTypesIncompatible,
                location,
                propSymbol.Name,
                propSymbol.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                targetPath,
                targetType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                "target property does not support relational (<, <=, >, >=) comparison"));
        }
    }
}
