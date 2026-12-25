using System.Collections.Immutable;
using Ling.Filter.Analyzers.Diagnostics;
using Ling.Filter.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Ling.Filter.Analyzers;

/// <summary>
/// Analyzes methods marked with <c>[CustomFilter]</c> to ensure they meet the signature contract (<c>LF0006</c>)
/// inside either an <c>IFilterable&lt;TEntity&gt;</c> model or a <c>[FilterProfile(typeof(TModel), typeof(TEntity))]</c> static class.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CustomFilterMethodAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [
        DiagnosticDescriptors.InvalidCustomFilterMethod,
    ];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeMethodDeclaration, SyntaxKind.MethodDeclaration);
    }

    private static void AnalyzeMethodDeclaration(SyntaxNodeAnalysisContext context)
    {
        if (context.Node is not MethodDeclarationSyntax methodSyntax || methodSyntax.AttributeLists.Count == 0)
        {
            return;
        }

        if (context.SemanticModel.GetDeclaredSymbol(methodSyntax, context.CancellationToken) is not IMethodSymbol methodSymbol ||
            methodSymbol.IsErrorType() ||
            methodSymbol.ContainingType is not { } containingType)
        {
            return;
        }

        var hasCustomFilter = methodSymbol.GetAttributes().Any(static a =>
            a.AttributeClass?.GetFullyQualifiedMetadataName() == Constants.CustomFilterAttributeMetadataName);

        if (!hasCustomFilter)
        {
            return;
        }

        var location = methodSyntax.Identifier.GetLocation();

        // Case 1: Inside a [FilterProfile(typeof(TModel), typeof(TEntity))] class
        if (containingType.TryGetFilterProfileTypes(out var profileModel, out var profileEntity, out _) &&
            profileModel is not null &&
            profileEntity is not null)
        {
            if (!methodSymbol.IsStatic)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.InvalidCustomFilterMethod,
                    location,
                    methodSymbol.Name,
                    "must be static when declared inside a [FilterProfile] class"));
                return;
            }

            if (methodSymbol.IsGenericMethod ||
                methodSymbol.Parameters.Length != 1 ||
                !SymbolEqualityComparer.Default.Equals(methodSymbol.Parameters[0].Type, profileModel))
            {
                var modelDisplay = profileModel.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.InvalidCustomFilterMethod,
                    location,
                    methodSymbol.Name,
                    $"must be non-generic and accept a single parameter of type '{modelDisplay}'"));
                return;
            }

            if (!IsValidExpressionReturnTypeForEntity(methodSymbol.ReturnType, profileEntity))
            {
                var entityDisplay = profileEntity.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.InvalidCustomFilterMethod,
                    location,
                    methodSymbol.Name,
                    $"must return Expression<Func<{entityDisplay}, bool>>?"));
            }

            return;
        }

        // Case 2: Inside a model implementing IFilterable<TEntity>
        var filterInterfaces = containingType.GetImplementedGenericInterfaces(Constants.IFilterableMetadataName).ToArray();
        if (filterInterfaces.Length == 0)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.InvalidCustomFilterMethod,
                location,
                methodSymbol.Name,
                "must be declared inside a type implementing IFilterable<TEntity> or decorated with [FilterProfile]"));
            return;
        }

        if (methodSymbol.IsStatic)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.InvalidCustomFilterMethod,
                location,
                methodSymbol.Name,
                "cannot be static"));
            return;
        }

        if (methodSymbol.IsGenericMethod || methodSymbol.Parameters.Length > 0)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.InvalidCustomFilterMethod,
                location,
                methodSymbol.Name,
                "must be non-generic and take zero parameters"));
            return;
        }

        if (!IsValidExpressionReturnType(methodSymbol.ReturnType, filterInterfaces))
        {
            var expectedTypes = string.Join(
                " or ",
                filterInterfaces.Select(static i => $"Expression<Func<{i.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}, bool>>?"));

            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.InvalidCustomFilterMethod,
                location,
                methodSymbol.Name,
                $"must return {expectedTypes}"));
        }
    }

    private static bool IsValidExpressionReturnType(ITypeSymbol returnType, INamedTypeSymbol[] filterInterfaces)
    {
        return filterInterfaces.Any(iface => IsValidExpressionReturnTypeForEntity(returnType, iface.TypeArguments[0]));
    }

    private static bool IsValidExpressionReturnTypeForEntity(ITypeSymbol returnType, ITypeSymbol entityType)
    {
        if (returnType is not INamedTypeSymbol { TypeArguments.Length: 1 } exprType ||
            exprType.GetFullyQualifiedMetadataName() != "System.Linq.Expressions.Expression`1")
        {
            return false;
        }

        if (exprType.TypeArguments[0] is not INamedTypeSymbol { TypeArguments.Length: 2 } funcType ||
            funcType.GetFullyQualifiedMetadataName() != "System.Func`2" ||
            funcType.TypeArguments[1].SpecialType != SpecialType.System_Boolean)
        {
            return false;
        }

        return SymbolEqualityComparer.Default.Equals(funcType.TypeArguments[0], entityType);
    }
}
