using Ling.Filter.Generators.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Ling.Filter.Generators;

/// <summary>
/// Roslyn incremental source generator that synthesizes cross-assembly strongly-typed query extension methods
/// for <c>static partial</c> classes decorated with <c>[FilterProfile(typeof(TModel), typeof(TEntity))]</c>.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class FilterProfileGenerator : IIncrementalGenerator
{
    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var profiles = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                Constants.FilterProfileAttributeMetadataName,
                predicate: static (node, _) => IsCandidateProfileSyntax(node),
                transform: static (ctx, ct) => FilterGenerator.Parser.TryParseProfile(ctx, ct))
            .Where(static spec => spec is not null)
            .Collect();

        context.RegisterSourceOutput(profiles, static (spc, allProfiles) =>
        {
            if (allProfiles.IsDefaultOrEmpty)
            {
                return;
            }

            // Detect duplicate (Model, Entity) pairs across the compilation; LF0011 reports the error
            var pairCounts = new Dictionary<(string Model, string Entity), int>(allProfiles.Length);
            foreach (var profile in allProfiles)
            {
                if (profile is null)
                {
                    continue;
                }

                var key = (profile.ModelFullName, profile.Target.EntityFullName);
                pairCounts[key] = pairCounts.TryGetValue(key, out var count) ? count + 1 : 1;
            }

            foreach (var profile in allProfiles)
            {
                if (profile is null)
                {
                    continue;
                }

                var key = (profile.ModelFullName, profile.Target.EntityFullName);
                if (pairCounts.TryGetValue(key, out var count) && count > 1)
                {
                    continue;
                }

                var sourceText = FilterGenerator.Execute.GenerateProfileSource(profile);
                spc.AddSource($"{profile.Hierarchy.FilenameHint}.FilterProfile.g.cs", sourceText);
            }
        });
    }

    internal static bool IsCandidateProfileSyntax(SyntaxNode node)
    {
        return node is ClassDeclarationSyntax classDecl &&
               classDecl.Modifiers.Any(SyntaxKind.StaticKeyword) &&
               classDecl.Modifiers.Any(SyntaxKind.PartialKeyword);
    }
}
