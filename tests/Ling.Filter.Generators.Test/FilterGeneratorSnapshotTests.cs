using Ling.Filter.Generators.Test.Common;
using Microsoft.CodeAnalysis;

namespace Ling.Filter.Generators.Test;

public sealed class FilterGeneratorSnapshotTests
{
    [Fact]
    public void GeneratesCleanCode_ForStandardClassNestedRecordAndStruct()
    {
        const string source = """
            using System;
            using Ling.Filter;

            namespace DemoApp;

            public sealed class User
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
                public int Age { get; set; }
                public DateTime CreatedAt { get; set; }
            }

            public partial class OuterContainer
            {
                public sealed partial record NestedUserFilter : IFilterable<User>, ISortable<User>, IPagedFilter
                {
                    [StringFilter(StringFilterMode.Contains, Trim = true)]
                    public string? Name { get; set; }

                    public int? MinAge { get; set; }

                    [DateFilter(DatePrecision.Day)]
                    public DateTime? CreatedAt { get; set; }

                    public string? SortBy { get; set; }
                    public bool SortDescending { get; set; }
                    public int? Page { get; set; }
                    public int? PageSize { get; set; }
                }
            }

            public partial struct StructUserFilter : IFilterable<User>
            {
                public int? Id { get; set; }
            }
            """;

        var (outputCompilation, genDiagnostics, runResult) = GeneratorTestRunner.RunGenerator(source);

        Assert.Empty(genDiagnostics);
        var compileDiagnostics = outputCompilation.GetDiagnostics()
            .Where(static d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning)
            .ToArray();
        Assert.Empty(compileDiagnostics);

        Assert.Equal(2, runResult.GeneratedTrees.Length);

        var nestedGenerated = runResult.GeneratedTrees
            .Single(static t => t.FilePath.EndsWith("DemoApp.OuterContainer.NestedUserFilter.Filter.g.cs", StringComparison.Ordinal))
            .GetText()
            .ToString();

        Assert.Contains("partial class OuterContainer", nestedGenerated);
        Assert.Contains("partial record NestedUserFilter", nestedGenerated);
        Assert.Contains("public global::System.Linq.Expressions.Expression<global::System.Func<global::DemoApp.User, bool>> ToExpression()", nestedGenerated);
        Assert.Contains("public global::System.Linq.IQueryable<global::DemoApp.User> Apply(", nestedGenerated);
        Assert.Contains("public bool IsMatch(global::DemoApp.User entity)", nestedGenerated);
        Assert.Contains("public global::System.Linq.IQueryable<global::DemoApp.User> ApplySort(", nestedGenerated);
        Assert.DoesNotContain("public string? SortBy", nestedGenerated);
        Assert.DoesNotContain("public int? Page", nestedGenerated);
        Assert.Contains("DatePrecisionHelper.GetRange", nestedGenerated);
    }

    [Fact]
    public void SynthesizesMissingSortAndPagingProperties_AndDeduplicatesInheritedAndMultiPartDeclarations()
    {
        const string source = """
            using Ling.Filter;

            namespace DemoApp;

            public sealed class Order { public int Id { get; set; } public string Code { get; set; } = ""; }

            public abstract partial class BasePagedQuery : IPagedFilter
            {
            }

            // First partial declaration intentionally has NO base list
            public sealed partial class OrderQuery
            {
                public string? Code { get; set; }
            }

            public sealed partial class OrderQuery : BasePagedQuery, IFilterable<Order>, ISortable<Order>
            {
            }
            """;

        var (outputCompilation, genDiagnostics, runResult) = GeneratorTestRunner.RunGenerator(source);

        Assert.Empty(genDiagnostics);
        var compileErrors = outputCompilation.GetDiagnostics()
            .Where(static d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning)
            .ToArray();
        Assert.Empty(compileErrors);

        Assert.Equal(2, runResult.GeneratedTrees.Length);

        var baseGenerated = runResult.GeneratedTrees
            .Single(static t => t.FilePath.EndsWith("DemoApp.BasePagedQuery.Filter.g.cs", StringComparison.Ordinal))
            .GetText()
            .ToString();
        Assert.Contains("public int? Page { get; set; }", baseGenerated);
        Assert.Contains("public int? PageSize { get; set; }", baseGenerated);

        var orderGenerated = runResult.GeneratedTrees
            .Single(static t => t.FilePath.EndsWith("DemoApp.OrderQuery.Filter.g.cs", StringComparison.Ordinal))
            .GetText()
            .ToString();
        Assert.Contains("public string? SortBy { get; set; }", orderGenerated);
        Assert.Contains("public bool SortDescending { get; set; }", orderGenerated);
        // Inherited from BasePagedQuery -> must NOT re-emit Page/PageSize on OrderQuery
        Assert.DoesNotContain("public int? Page", orderGenerated);
    }

    [Fact]
    public void GeneratesExplicitInterfaceAndNamedMethods_WhenImplementingMultipleEntities()
    {
        const string source = """
            using Ling.Filter;

            namespace DemoApp;

            public sealed class ActiveOrder { public string Code { get; set; } = ""; }
            public sealed class ArchivedOrder { public string Code { get; set; } = ""; }

            public sealed partial class SharedOrderFilter : IFilterable<ActiveOrder>, IFilterable<ArchivedOrder>
            {
                public string? Code { get; set; }
            }
            """;

        var (outputCompilation, genDiagnostics, runResult) = GeneratorTestRunner.RunGenerator(source);

        Assert.Empty(genDiagnostics);
        Assert.Empty(outputCompilation.GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error));

        var generated = Assert.Single(runResult.GeneratedTrees).GetText().ToString();
        Assert.Contains("IFilterable<global::DemoApp.ActiveOrder>.ToExpression()", generated);
        Assert.Contains("ToActiveOrderExpression()", generated);
        Assert.Contains("IFilterable<global::DemoApp.ArchivedOrder>.ToExpression()", generated);
        Assert.Contains("ToArchivedOrderExpression()", generated);
    }

    [Fact]
    public void RespectsUserDefinedToExpressionOrApplyOverrides()
    {
        const string source = """
            using System;
            using System.Linq.Expressions;
            using Ling.Filter;

            namespace DemoApp;

            public sealed class Item { public int Id { get; set; } }

            public sealed partial class CustomItemFilter : IFilterable<Item>
            {
                public int? Id { get; set; }

                public Expression<Func<Item, bool>> ToExpression() => x => x.Id > 0;
            }
            """;

        var (outputCompilation, genDiagnostics, runResult) = GeneratorTestRunner.RunGenerator(source);

        Assert.Empty(genDiagnostics);
        Assert.Empty(outputCompilation.GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error));

        var generated = Assert.Single(runResult.GeneratedTrees).GetText().ToString();
        Assert.DoesNotContain("ToExpression()", generated);
        Assert.Contains("Apply(", generated);
    }

    [Fact]
    public void FilterProfileGenerator_EmitsProfileExtensions_AndSuppressesDuplicatePairs()
    {
        const string source = """
            using Ling.Filter;

            namespace DemoApp;

            public sealed class Order { public int Id { get; set; } public string OrderNo { get; set; } = ""; }

            // Contract-style partial DTO with ISortFilter + IPagedFilter (no entity reference!)
            public sealed partial class OrderQueryDto : ISortFilter, IPagedFilter
            {
                public string? OrderNo { get; set; }
            }

            [FilterProfile(typeof(OrderQueryDto), typeof(Order))]
            [DefaultSort(nameof(Order.Id), Descending = true)]
            public static partial class OrderProfile;
            """;

        var (outputCompilation, genDiagnostics, runResult) = GeneratorTestRunner.RunGenerator(source);

        Assert.Empty(genDiagnostics);
        var compileErrors = outputCompilation.GetDiagnostics()
            .Where(static d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning)
            .ToArray();
        Assert.Empty(compileErrors);

        // Both generators emit cleanly: FilterGenerator for OrderQueryDto + FilterProfileGenerator for OrderProfile
        Assert.Equal(2, runResult.GeneratedTrees.Length);
        var profileCode = runResult.GeneratedTrees
            .Single(static t => t.FilePath.EndsWith("DemoApp.OrderProfile.FilterProfile.g.cs", StringComparison.Ordinal))
            .GetText()
            .ToString();

        Assert.Contains("public static global::System.Linq.Expressions.Expression<global::System.Func<global::DemoApp.Order, bool>> ToExpression(", profileCode);
        Assert.Contains("public static global::System.Linq.IQueryable<global::DemoApp.Order> ApplyQuery(", profileCode);
        Assert.Contains("public static bool IsMatch(this global::DemoApp.OrderQueryDto filter, global::DemoApp.Order entity)", profileCode);
    }
}
