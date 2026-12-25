using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Ling.Filter.Extensions;

/// <summary>
/// Extension methods for <see cref="ISymbol"/> inspection.
/// </summary>
internal static class ISymbolExtensions
{
    private static readonly SymbolDisplayFormat s_fullyQualifiedMetadataFormat = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

    /// <summary>
    /// Gets the <c>global::</c>-prefixed fully qualified C# type name for <paramref name="symbol"/>.
    /// </summary>
    public static string GetFullyQualifiedName(this ISymbol symbol)
    {
        return symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    /// <summary>
    /// Gets the fully qualified metadata name without <c>global::</c> for <paramref name="symbol"/>.
    /// </summary>
    public static string GetFullyQualifiedMetadataName(this ISymbol symbol)
    {
        if (symbol is INamedTypeSymbol { IsGenericType: true } namedType && !SymbolEqualityComparer.Default.Equals(namedType, namedType.ConstructedFrom))
        {
            return namedType.ConstructedFrom.GetFullyQualifiedMetadataName();
        }

        if (symbol is INamedTypeSymbol { Arity: > 0 } genericDefinition)
        {
            return $"{genericDefinition.ToDisplayString(s_fullyQualifiedMetadataFormat)}`{genericDefinition.Arity}";
        }

        return symbol.ToDisplayString(s_fullyQualifiedMetadataFormat);
    }

    /// <summary>
    /// Checks whether <paramref name="symbol"/> represents or references a compiler error type.
    /// </summary>
    public static bool IsErrorType(this ISymbol symbol) => symbol switch
    {
        IErrorTypeSymbol => true,
        IFieldSymbol { Type.TypeKind: TypeKind.Error } => true,
        IPropertySymbol { Type.TypeKind: TypeKind.Error } => true,
        IMethodSymbol { ReturnType.TypeKind: TypeKind.Error } => true,
        IParameterSymbol { Type.TypeKind: TypeKind.Error } => true,
        ITypeSymbol { TypeKind: TypeKind.Error } => true,
        _ => symbol.Kind is SymbolKind.ErrorType,
    };

    /// <summary>
    /// Determines whether <paramref name="typeSymbol"/> and all of its containing types are declared <c>partial</c>
    /// and have zero generic type parameters on containing types.
    /// </summary>
    public static bool IsSupportedPartialHierarchy(this INamedTypeSymbol typeSymbol, out string? failureReason)
    {
        if (typeSymbol.Arity > 0)
        {
            failureReason = $"type '{typeSymbol.Name}' cannot have generic type parameters";
            return false;
        }

        for (var current = typeSymbol; current is not null; current = current.ContainingType)
        {
            if (current.Arity > 0)
            {
                failureReason = $"containing type '{current.Name}' cannot have generic type parameters";
                return false;
            }

            var hasPartialDeclaration = current.DeclaringSyntaxReferences.Any(static syntaxRef =>
                syntaxRef.GetSyntax() is TypeDeclarationSyntax typeSyntax &&
                typeSyntax.Modifiers.Any(static m => m.IsKind(SyntaxKind.PartialKeyword)));

            if (!hasPartialDeclaration)
            {
                failureReason = ReferenceEquals(current, typeSymbol)
                    ? $"type '{typeSymbol.Name}' must be declared partial"
                    : $"containing type '{current.Name}' must be declared partial";
                return false;
            }
        }

        failureReason = null;
        return true;
    }

    /// <summary>
    /// Returns all attributes applied directly to <paramref name="property"/> merged with any attributes applied
    /// directly to its corresponding positional <c>record</c> / <c>record struct</c> primary constructor parameter.
    /// </summary>
    public static ImmutableArray<AttributeData> GetEffectivePropertyAttributes(this IPropertySymbol property)
    {
        var propAttrs = property.GetAttributes();
        var paramSymbol = property.TryGetRecordPrimaryConstructorParameter();
        if (paramSymbol is null)
        {
            return propAttrs;
        }

        var paramAttrs = paramSymbol.GetAttributes();
        if (paramAttrs.IsEmpty)
        {
            return propAttrs;
        }

        if (propAttrs.IsEmpty)
        {
            return paramAttrs;
        }

        var builder = ImmutableArray.CreateBuilder<AttributeData>(propAttrs.Length + paramAttrs.Length);
        builder.AddRange(paramAttrs);
        builder.AddRange(propAttrs);
        return builder.ToImmutable();
    }

    /// <summary>
    /// Finds the corresponding primary-constructor <see cref="IParameterSymbol"/> when <paramref name="property"/>
    /// is synthesized from (or matches) a positional <c>record</c> or <c>record struct</c> primary constructor parameter.
    /// </summary>
    public static IParameterSymbol? TryGetRecordPrimaryConstructorParameter(this IPropertySymbol property)
    {
        if (property.ContainingType is not { IsRecord: true } recordType)
        {
            return null;
        }

        foreach (var ctor in recordType.InstanceConstructors)
        {
            if (ctor.Parameters.Length == 0)
            {
                continue;
            }

            var isPrimaryRecordCtor = ctor.DeclaringSyntaxReferences.Any(static r => r.GetSyntax() is RecordDeclarationSyntax);
            if (!isPrimaryRecordCtor)
            {
                continue;
            }

            foreach (var param in ctor.Parameters)
            {
                if (string.Equals(param.Name, property.Name, StringComparison.Ordinal))
                {
                    return param;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Determines whether an entity or model property is decorated with <c>[FilterIgnore]</c>.
    /// </summary>
    public static bool HasFilterIgnoreAttribute(this IPropertySymbol property)
    {
        return property.GetEffectivePropertyAttributes().Any(static a =>
            a.AttributeClass?.GetFullyQualifiedMetadataName() == Constants.FilterIgnoreAttributeMetadataName);
    }

    /// <summary>
    /// Extracts the <c>(ModelType, EntityType)</c> pair from a <c>[FilterProfile(typeof(TModel), typeof(TEntity))]</c>
    /// attribute applied to <paramref name="typeSymbol"/>, if present and valid.
    /// </summary>
    public static bool TryGetFilterProfileTypes(
        this INamedTypeSymbol typeSymbol,
        out INamedTypeSymbol? modelType,
        out INamedTypeSymbol? entityType,
        out AttributeData? profileAttribute)
    {
        foreach (var attr in typeSymbol.GetAttributes())
        {
            if (attr.AttributeClass?.GetFullyQualifiedMetadataName() == Constants.FilterProfileAttributeMetadataName &&
                attr.ConstructorArguments.Length == 2 &&
                attr.ConstructorArguments[0].Value is INamedTypeSymbol m &&
                attr.ConstructorArguments[1].Value is INamedTypeSymbol e &&
                !m.IsErrorType() &&
                !e.IsErrorType())
            {
                modelType = m;
                entityType = e;
                profileAttribute = attr;
                return true;
            }
        }

        modelType = null;
        entityType = null;
        profileAttribute = null;
        return false;
    }
}
