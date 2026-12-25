using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Ling.Filter.CodeFixes;

/// <summary>
/// Provides a Roslyn code fix for <c>LF0005</c> that decorates an unmapped property or positional <c>record</c> parameter
/// on a filter model with <c>[FilterIgnore]</c> (adding <c>using Ling.Filter.Annotations;</c> if not already imported).
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(AddFilterIgnoreAttributeCodeFixProvider)), Shared]
public sealed class AddFilterIgnoreAttributeCodeFixProvider : CodeFixProvider
{
    private const string EquivalenceKey = "Ling.Filter.AddFilterIgnoreAttribute";

    /// <inheritdoc/>
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
    [
        DiagnosticIds.UnmappedFilterPropertyId,
    ];

    /// <inheritdoc/>
    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc/>
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return;
        }

        var diagnostic = context.Diagnostics[0];
        var node = root.FindNode(diagnostic.Location.SourceSpan);

        if (node.FirstAncestorOrSelf<PropertyDeclarationSyntax>() is { } propDeclaration)
        {
            context.RegisterCodeFix(
                CodeAction.Create(
                    title: "Add [FilterIgnore] attribute",
                    createChangedDocument: ct => AddFilterIgnoreToPropertyAsync(context.Document, propDeclaration, ct),
                    equivalenceKey: EquivalenceKey),
                diagnostic);
            return;
        }

        if (node.FirstAncestorOrSelf<ParameterSyntax>() is { Parent.Parent: RecordDeclarationSyntax } recordParam)
        {
            context.RegisterCodeFix(
                CodeAction.Create(
                    title: "Add [FilterIgnore] attribute",
                    createChangedDocument: ct => AddFilterIgnoreToRecordParameterAsync(context.Document, recordParam, ct),
                    equivalenceKey: EquivalenceKey),
                diagnostic);
        }
    }

    private static async Task<Document> AddFilterIgnoreToPropertyAsync(
        Document document,
        PropertyDeclarationSyntax propertyDeclaration,
        CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is not CompilationUnitSyntax compilationUnit)
        {
            return document;
        }

        var eol = GetEndOfLineTrivia(compilationUnit);
        var leadingTrivia = propertyDeclaration.GetLeadingTrivia();
        var indentation = leadingTrivia.LastOrDefault(static t => t.IsKind(SyntaxKind.WhitespaceTrivia));
        var propIndentList = indentation == default
            ? SyntaxTriviaList.Empty
            : SyntaxFactory.TriviaList(indentation);

        var attrNode = CreateFilterIgnoreAttributeList();

        PropertyDeclarationSyntax updatedProperty;
        if (propertyDeclaration.AttributeLists.Count == 0)
        {
            var positionedAttr = attrNode
                .WithLeadingTrivia(leadingTrivia)
                .WithTrailingTrivia(eol);

            updatedProperty = propertyDeclaration
                .WithLeadingTrivia(propIndentList)
                .WithAttributeLists(SyntaxFactory.SingletonList(positionedAttr));
        }
        else
        {
            var positionedAttr = attrNode
                .WithLeadingTrivia(propIndentList)
                .WithTrailingTrivia(eol);

            updatedProperty = propertyDeclaration.AddAttributeLists(positionedAttr);
        }

        var newCompilationUnit = EnsureAnnotationsUsing(
            compilationUnit.ReplaceNode(propertyDeclaration, updatedProperty),
            eol);

        return document.WithSyntaxRoot(newCompilationUnit);
    }

    private static async Task<Document> AddFilterIgnoreToRecordParameterAsync(
        Document document,
        ParameterSyntax parameterSyntax,
        CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is not CompilationUnitSyntax compilationUnit)
        {
            return document;
        }

        var eol = GetEndOfLineTrivia(compilationUnit);
        var leadingTrivia = parameterSyntax.GetLeadingTrivia();
        var attrNode = CreateFilterIgnoreAttributeList()
            .WithTrailingTrivia(SyntaxFactory.Space);

        ParameterSyntax updatedParameter;
        if (parameterSyntax.AttributeLists.Count == 0)
        {
            updatedParameter = parameterSyntax
                .WithoutLeadingTrivia()
                .WithAttributeLists(SyntaxFactory.SingletonList(attrNode.WithLeadingTrivia(leadingTrivia)));
        }
        else
        {
            updatedParameter = parameterSyntax.AddAttributeLists(attrNode);
        }

        var newCompilationUnit = EnsureAnnotationsUsing(
            compilationUnit.ReplaceNode(parameterSyntax, updatedParameter),
            eol);

        return document.WithSyntaxRoot(newCompilationUnit);
    }

    private static AttributeListSyntax CreateFilterIgnoreAttributeList()
    {
        return SyntaxFactory.AttributeList(
            SyntaxFactory.SingletonSeparatedList(
                SyntaxFactory.Attribute(SyntaxFactory.IdentifierName("FilterIgnore"))));
    }

    private static SyntaxTrivia GetEndOfLineTrivia(CompilationUnitSyntax compilationUnit)
    {
        var eol = compilationUnit
            .DescendantTrivia()
            .FirstOrDefault(static t => t.IsKind(SyntaxKind.EndOfLineTrivia));
        return eol == default ? SyntaxFactory.CarriageReturnLineFeed : eol;
    }

    private static CompilationUnitSyntax EnsureAnnotationsUsing(
        CompilationUnitSyntax compilationUnit,
        SyntaxTrivia eol)
    {
        var hasAnnotationsUsing = compilationUnit.Usings.Any(static u =>
            u.Name?.ToString() == Constants.AnnotationsNamespace);

        if (hasAnnotationsUsing)
        {
            return compilationUnit;
        }

        var usingDirective = SyntaxFactory.UsingDirective(
            SyntaxFactory.ParseName(Constants.AnnotationsNamespace)
                .WithLeadingTrivia(SyntaxFactory.Space));

        if (compilationUnit.Usings.Count > 0)
        {
            var lastUsing = compilationUnit.Usings[^1];
            usingDirective = usingDirective.WithTrailingTrivia(lastUsing.GetTrailingTrivia());
            return compilationUnit.WithUsings(compilationUnit.Usings.Add(usingDirective));
        }

        usingDirective = usingDirective.WithTrailingTrivia(eol, eol);
        return compilationUnit.WithUsings(SyntaxFactory.SingletonList(usingDirective));
    }
}
