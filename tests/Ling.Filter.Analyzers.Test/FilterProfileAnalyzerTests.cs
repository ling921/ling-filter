using Ling.Filter.Analyzers.Diagnostics;
using Ling.Filter.Analyzers.Test.Common;

namespace Ling.Filter.Analyzers.Test;

public sealed class FilterProfileAnalyzerTests
{
    [Fact]
    public async Task ReportsLF0011_WhenDuplicateProfilesTargetSameModelAndEntityPair()
    {
        const string source = """
            using Ling.Filter;

            public class Order { public int Id { get; set; } }
            public class OrderQuery { public int? Id { get; set; } }

            [{|#0:FilterProfile(typeof(OrderQuery), typeof(Order))|}]
            public static partial class OrderProfileA;

            [{|#1:FilterProfile(typeof(OrderQuery), typeof(Order))|}]
            public static partial class OrderProfileB;
            """;

        var d0 = CSharpAnalyzerVerifier<FilterProfileAnalyzer>
            .Diagnostic(DiagnosticDescriptors.DuplicateFilterProfile)
            .WithLocation(0)
            .WithArguments("OrderQuery", "Order", "OrderProfileB");

        var d1 = CSharpAnalyzerVerifier<FilterProfileAnalyzer>
            .Diagnostic(DiagnosticDescriptors.DuplicateFilterProfile)
            .WithLocation(1)
            .WithArguments("OrderQuery", "Order", "OrderProfileA");

        await CSharpAnalyzerVerifier<FilterProfileAnalyzer>.VerifyAnalyzerAsync(source, d0, d1);
    }

    [Fact]
    public async Task ReportsLF0012_LF0003_LF0002_LF0008_AndLF0005_ForProfileMemberOverridesAndUnmappedProperties()
    {
        const string source = """
            using Ling.Filter;

            public class Order
            {
                public int Id { get; set; }
                public string OrderNo { get; set; } = "";
            }

            public class OrderQuery
            {
                public int? Id { get; set; }
                public string? Keyword { get; set; }
                public string? UnmappedProp { get; set; }
            }

            [FilterProfile(typeof(OrderQuery), typeof(Order))]
            [{|#0:StringFilter(StringFilterMode.Contains)|}]
            [{|#1:StringFilter(StringFilterMode.Contains, Member = "MissingProp")|}]
            [{|#2:StringFilter(StringFilterMode.Contains, Target = "OrderNo", Member = nameof(OrderQuery.Id))|}]
            [{|#3:StringFilter(StringFilterMode.Contains, Target = "UnknownColumn", Member = nameof(OrderQuery.Keyword))|}]
            public static partial class {|#4:OrderProfile|};
            """;

        var d0 = CSharpAnalyzerVerifier<FilterProfileAnalyzer>
            .Diagnostic(DiagnosticDescriptors.InvalidFilterProfileMember)
            .WithLocation(0)
            .WithArguments("StringFilterAttribute", "must specify Member = nameof(OrderQuery.PropertyName) when applied to a [FilterProfile] class");

        var d1 = CSharpAnalyzerVerifier<FilterProfileAnalyzer>
            .Diagnostic(DiagnosticDescriptors.InvalidFilterProfileMember)
            .WithLocation(1)
            .WithArguments("StringFilterAttribute", "member 'MissingProp' was not found as a public readable property on 'OrderQuery'");

        var d2 = CSharpAnalyzerVerifier<FilterProfileAnalyzer>
            .Diagnostic(DiagnosticDescriptors.AttributeIncompatibleWithPropertyType)
            .WithLocation(2)
            .WithArguments("StringFilterAttribute", "Id", "int?", "expected 'string'");

        var d3 = CSharpAnalyzerVerifier<FilterProfileAnalyzer>
            .Diagnostic(DiagnosticDescriptors.TargetPropertyPathNotFound)
            .WithLocation(3)
            .WithArguments("UnknownColumn", "Order", "UnknownColumn");

        var d4 = CSharpAnalyzerVerifier<FilterProfileAnalyzer>
            .Diagnostic(DiagnosticDescriptors.UnmappedFilterProperty)
            .WithLocation(4)
            .WithArguments("OrderQuery.UnmappedProp", "Order");

        await CSharpAnalyzerVerifier<FilterProfileAnalyzer>.VerifyAnalyzerAsync(source, d0, d1, d2, d3, d4);
    }

    [Fact]
    public async Task ReportsLF0001_WhenProfileClassIsNotStaticOrNotPartial()
    {
        const string source = """
            using Ling.Filter;

            public class Order { public int Id { get; set; } }
            public class OrderQuery { public int? Id { get; set; } }

            [FilterProfile(typeof(OrderQuery), typeof(Order))]
            public partial class {|#0:NonStaticProfile|} { }
            """;

        var expected = CSharpAnalyzerVerifier<FilterProfileAnalyzer>
            .Diagnostic(DiagnosticDescriptors.FilterTypeMustBePartial)
            .WithLocation(0)
            .WithArguments("[FilterProfile] class 'NonStaticProfile' must be declared static partial");

        await CSharpAnalyzerVerifier<FilterProfileAnalyzer>.VerifyAnalyzerAsync(source, expected);
    }

    [Fact]
    public async Task AllowsNonPartialDtoImplementingISortFilterAndIPagedFilterManually_WithoutLF0001()
    {
        const string source = """
            using Ling.Filter;

            public class ManualPagedSortDto : ISortFilter, IPagedFilter
            {
                public string? SortBy { get; set; }
                public bool SortDescending { get; set; }
                public int? Page { get; set; }
                public int? PageSize { get; set; }
            }
            """;

        await CSharpAnalyzerVerifier<FilterTypeDeclarationAnalyzer>.VerifyAnalyzerAsync(source);
    }

    [Fact]
    public async Task ValidatesStaticCustomFilterMethodInsideProfile_AndReportsLF0006OnInvalidSignature()
    {
        const string source = """
            using System;
            using System.Linq.Expressions;
            using Ling.Filter;

            public class Order { public int Id { get; set; } }
            public class OrderQuery { public int? Id { get; set; } }

            [FilterProfile(typeof(OrderQuery), typeof(Order))]
            public static partial class OrderProfile
            {
                [CustomFilter]
                private static Expression<Func<Order, bool>>? ValidCustom(OrderQuery q) => null;

                [CustomFilter]
                private static Expression<Func<Order, bool>>? {|#0:MissingParam|}() => null;
            }
            """;

        var expected = CSharpAnalyzerVerifier<CustomFilterMethodAnalyzer>
            .Diagnostic(DiagnosticDescriptors.InvalidCustomFilterMethod)
            .WithLocation(0)
            .WithArguments("MissingParam", "must be non-generic and accept a single parameter of type 'OrderQuery'");

        await CSharpAnalyzerVerifier<CustomFilterMethodAnalyzer>.VerifyAnalyzerAsync(source, expected);
    }
}
