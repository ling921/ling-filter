using Ling.Filter;
using Ling.Filter.Test.Common;
using Microsoft.EntityFrameworkCore;

namespace Ling.Filter.Test;

public sealed partial class CompanyNestedFilter : IFilterable<CompanyEntity>
{
    public string? Country { get; set; }

    [StringFilter(StringFilterMode.Contains, CaseInsensitive = true)]
    public string? Title { get; set; }
}

public sealed partial class DepartmentNestedFilter : IFilterable<DepartmentEntity>
{
    public string? Name { get; set; }

    public CompanyNestedFilter? Company { get; set; }
}

public sealed partial class EmployeeTagNestedFilter : IFilterable<EmployeeTagEntity>
{
    [StringFilter(StringFilterMode.StartsWith, nameof(EmployeeTagEntity.Label))]
    public string? LabelPrefix { get; set; }

    public int? MinScore { get; set; }
}

public sealed partial class AggregateEmployeeFilter : IFilterable<EmployeeEntity>
{
    public DepartmentNestedFilter? Department { get; set; }

    [FilterField("Department.Company")]
    public CompanyNestedFilter? DirectCompany { get; set; }

    [CollectionFilter(nameof(EmployeeEntity.Tags), CollectionQuantifier.Any)]
    public EmployeeTagNestedFilter? AnyTag { get; set; }

    [CollectionFilter(nameof(EmployeeEntity.Tags), CollectionQuantifier.All)]
    public EmployeeTagNestedFilter? AllTags { get; set; }

    [CollectionFilter(nameof(EmployeeEntity.Tags), CollectionQuantifier.None)]
    public EmployeeTagNestedFilter? NoTag { get; set; }
}

public sealed partial record AgeThresholdSpec(int? MinAge = null, int? MaxAge = null) : IFilterable<EmployeeEntity>;

public sealed partial record StatusSpec(AccountStatus[]? Statuses = null) : IFilterable<EmployeeEntity>;

public sealed class SpecificationAndNestedFilterTests(SqliteTestFixture fixture) : IClassFixture<SqliteTestFixture>
{
    [Fact]
    public void HasActiveFilter_DetectsEmptyAndActiveStates_AcrossModelsProfilesAndNestedFilters()
    {
        var emptyAge = new AgeThresholdSpec();
        Assert.False(emptyAge.HasActiveFilter);

        var activeAge = new AgeThresholdSpec(MinAge: 30);
        Assert.True(activeAge.HasActiveFilter);

        // Nested child filter with empty child has HasActiveFilter == false
        var emptyNested = new AggregateEmployeeFilter
        {
            Department = new DepartmentNestedFilter { Company = new CompanyNestedFilter() },
            AnyTag = new EmployeeTagNestedFilter(),
        };
        Assert.False(emptyNested.HasActiveFilter);

        // Activating a deep child property flips HasActiveFilter to true
        emptyNested.Department.Company.Country = "CN";
        Assert.True(emptyNested.HasActiveFilter);

        // Profile HasActiveFilter
        ContractEmployeeQuery? nullDto = null;
        Assert.False(nullDto.HasActiveFilter());
        Assert.False(new ContractEmployeeQuery { ClientTraceId = "ignored" }.HasActiveFilter());
        Assert.True(new ContractEmployeeQuery { DepartmentName = "Engineering" }.HasActiveFilter());
    }

    [Fact]
    public async Task FilterExtensions_AndOrNot_PreserveIFilterableContract_AcrossSqlAndInMemory()
    {
        var age30Plus = new AgeThresholdSpec(MinAge: 30);              // 2 (35), 4 (41), 5 (30)
        var activeOnly = new StatusSpec([AccountStatus.Active]);        // 1, 2
        var emptySpec = new AgeThresholdSpec();                         // all

        // And: (Age >= 30) && (Status == Active) -> 2
        var andSpec = age30Plus.And(activeOnly);
        Assert.True(andSpec.HasActiveFilter);
        await fixture.AssertEmployeeFilterAsync(andSpec, 2);

        // And with empty filter short-circuits cleanly
        await fixture.AssertEmployeeFilterAsync(emptySpec.And(activeOnly), 1, 2);

        // Or: (Age >= 30) || (Status == Active) -> 1, 2, 4, 5
        var orSpec = age30Plus.Or(activeOnly);
        await fixture.AssertEmployeeFilterAsync(orSpec, 1, 2, 4, 5);

        // Not: !(Status == Active) -> 3, 4, 5
        var notSpec = activeOnly.Not();
        Assert.True(notSpec.HasActiveFilter);
        await fixture.AssertEmployeeFilterAsync(notSpec, 3, 4, 5);

        // Ad-hoc Expression overload: activeOnly.And(e => e.Salary > 20000m) -> 2
        var adHocSpec = activeOnly.And(e => e.Salary > 20000m);
        await fixture.AssertEmployeeFilterAsync(adHocSpec, 2);

        // Ad-hoc Or overload: activeOnly.Or(e => e.Id == 4) -> 1, 2, 4
        var adHocOrSpec = activeOnly.Or(e => e.Id == 4);
        await fixture.AssertEmployeeFilterAsync(adHocOrSpec, 1, 2, 4);
    }

    [Fact]
    public async Task NestedSingleNavigationFilter_TranslatesToPureSqlAndMatchesInMemory()
    {
        // Multi-level nested: Employee -> Department -> Company (Country == "CN", Title contains "acme") -> Ids 1, 2
        var deepNested = new AggregateEmployeeFilter
        {
            Department = new DepartmentNestedFilter
            {
                Name = "Engineering",
                Company = new CompanyNestedFilter { Country = "CN", Title = "ACME" },
            },
        };
        var sql = await fixture.AssertEmployeeFilterAsync(deepNested, 1, 2);
        Assert.DoesNotContain("Invoke", sql);

        // Multi-hop [FilterField("Department.Company")] directly to CompanyNestedFilter -> Id 3 (Globex Inc)
        var multiHop = new AggregateEmployeeFilter
        {
            DirectCompany = new CompanyNestedFilter { Title = "globex" },
        };
        await fixture.AssertEmployeeFilterAsync(multiHop, 3);
    }

    [Fact]
    public async Task NestedCollectionChildFilter_SupportsMultiConditionAnyAllAndNone_AcrossSqlAndInMemory()
    {
        // Any tag with Label starting with "cs" AND Score >= 90 -> only Id 1 (csharp: 95); Id 5 has csharp: 82!
        await fixture.AssertEmployeeFilterAsync(
            new AggregateEmployeeFilter
            {
                AnyTag = new EmployeeTagNestedFilter { LabelPrefix = "cs", MinScore = 90 },
            },
            1);

        // All tags have Score >= 85 -> Id 1 (95, 90), Id 2 (88), Id 4 (empty tags -> vacuous true)
        await fixture.AssertEmployeeFilterAsync(
            new AggregateEmployeeFilter
            {
                AllTags = new EmployeeTagNestedFilter { MinScore = 85 },
            },
            1, 2, 4);

        // None of the tags start with "cs" with Score >= 90 -> excludes Id 1 -> 2, 3, 4, 5
        await fixture.AssertEmployeeFilterAsync(
            new AggregateEmployeeFilter
            {
                NoTag = new EmployeeTagNestedFilter { LabelPrefix = "cs", MinScore = 90 },
            },
            2, 3, 4, 5);

        // Raw POCO with null Tags does not throw in IsMatch
        var nullTagsPoco = new EmployeeEntity { Id = 99, Tags = null! };
        Assert.False(new AggregateEmployeeFilter { AnyTag = new EmployeeTagNestedFilter { MinScore = 50 } }.IsMatch(nullTagsPoco));
        Assert.True(new AggregateEmployeeFilter { NoTag = new EmployeeTagNestedFilter { MinScore = 50 } }.IsMatch(nullTagsPoco));
    }
}
