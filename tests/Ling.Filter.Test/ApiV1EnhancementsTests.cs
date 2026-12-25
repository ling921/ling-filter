using System.Linq.Expressions;
using Ling.Filter.Annotations;
using Ling.Filter.Expressions;
using Ling.Filter.Test.Common;
using Microsoft.EntityFrameworkCore;

namespace Ling.Filter.Test;

// Positional record WITHOUT `property:` prefix AND omitting SortBy/SortDescending/Page/PageSize (auto-generated!)
public sealed partial record CleanRecordEmployeeQuery(
    [StringFilter(StringFilterMode.StartsWith, nameof(EmployeeEntity.Name))] string? NamePrefix = null,
    [FilterIgnore] string? CorrelationId = null)
    : IFilterable<EmployeeEntity>, ISortable<EmployeeEntity>, IPagedFilter;

// Readonly record struct omitting Page/PageSize (auto-generated with `init` accessors!)
public readonly partial record struct ReadonlyPagedEmployeeFilter(int? MinAge = null)
    : IFilterable<EmployeeEntity>, IPagedFilter;

// Pure sort + paged model (WITHOUT IFilterable<T>) working directly with ApplyQuery via IQueryModel<T>
[FilterOptions(AutoMapSortableProperties = false, ThrowOnUnknownSortField = true)]
[SortField("dept", "Department.Name")]
[SortField("age", nameof(EmployeeEntity.Age))]
[DefaultSort(nameof(EmployeeEntity.Status), Descending = false)]
[DefaultSort(nameof(EmployeeEntity.Age), Descending = true)]
public sealed partial class StrictSortOnlyPagedQuery : ISortable<EmployeeEntity>, IPagedFilter
{
}

[FilterOptions(AutoMapSortableProperties = false)]
[SortField("dept", "Department.Name")]
[DefaultSort(nameof(EmployeeEntity.Status), Descending = false)]
[DefaultSort(nameof(EmployeeEntity.Age), Descending = true)]
public sealed partial class StrictMultiDefaultSortQuery : ISortable<EmployeeEntity>
{
}

// Multi-file style partial declaration where first declaration has NO base list!
public sealed partial class SplitPartialEmployeeFilter
{
    public int? MinAge { get; set; }
}

public sealed partial class SplitPartialEmployeeFilter : IFilterable<EmployeeEntity>
{
    public string? DepartmentName { get; set; }
}

// Navigation flattening conventions + IList<T> inherited Count + NotStartsWith / NotEndsWith + Trim/NullOrEmpty
public sealed partial class FlattenedAndStringEdgeEmployeeFilter : IFilterable<EmployeeEntity>
{
    public string? DepartmentCompanyCountry { get; set; }

    [StringFilter(StringFilterMode.Contains, CaseInsensitive = true)]
    public string? DepartmentCompanyTitle { get; set; }

    public int? MinDepartmentId { get; set; }

    public IList<int>? DepartmentIds { get; set; }

    [StringFilter(StringFilterMode.NotStartsWith, nameof(EmployeeEntity.Name))]
    public string? ExcludedNamePrefix { get; set; }

    [StringFilter(StringFilterMode.NotEndsWith, nameof(EmployeeEntity.Email))]
    public string? ExcludedEmailSuffix { get; set; }

    [StringFilter(StringFilterMode.Contains, Target = nameof(EmployeeEntity.Name), IgnorePolicy = StringIgnorePolicy.NullOrEmpty, Trim = true)]
    public string? TrimmedNullOrEmptyName { get; set; }
}

[FilterOptions(
    DefaultStringMode = StringFilterMode.Contains,
    CaseInsensitiveStringsByDefault = true,
    DefaultLogic = CombineLogic.Or)]
public sealed partial class TopLevelOrAndCaseInsensitiveFilter : IFilterable<EmployeeEntity>
{
    [FilterField(nameof(EmployeeEntity.Name))]
    public string? NameTerm { get; set; }

    public int? Age { get; set; }
}

[FilterGroup("Combo", CombineLogic.Or)]
public sealed partial class RangeAndCustomInOrGroupFilter : IFilterable<EmployeeEntity>
{
    [RangeFilter(nameof(EmployeeEntity.Salary), Group = "Combo")]
    public ValueRange<decimal>? SalaryBand { get; set; }

    [CustomFilter(Group = "Combo")]
    public Expression<Func<EmployeeEntity, bool>>? IncludeSuspendedCustom()
    {
        return IncludeSuspended ? e => e.Status == AccountStatus.Suspended : null;
    }

    [FilterIgnore]
    public bool IncludeSuspended { get; set; }
}

public sealed partial class DatePrecisionRangeAndCollectionOverloadFilter : IFilterable<EmployeeEntity>
{
    [RangeFilter(nameof(EmployeeEntity.HiredAt), Precision = DatePrecision.Day)]
    public ValueRange<DateTime>? HiredDayRange { get; set; }

    [CollectionFilter(nameof(EmployeeEntity.Tags), CollectionQuantifier.Any, nameof(EmployeeTagEntity.Label), StringMode = StringFilterMode.StartsWith)]
    public string? TagPrefix { get; set; }

    [CollectionFilter(nameof(EmployeeEntity.Tags), CollectionQuantifier.None, nameof(EmployeeTagEntity.Label), StringMode = StringFilterMode.Equals)]
    public string? ExcludedTag { get; set; }
}

public sealed class ApiV1EnhancementsTests(SqliteTestFixture fixture) : IClassFixture<SqliteTestFixture>
{
    [Fact]
    public async Task PositionalRecordWithoutPropertyTarget_AutoSynthesizesSortAndPaging_AndSupportsMaxPageSizeAndOverflowGuard()
    {
        var recordQuery = new CleanRecordEmployeeQuery(NamePrefix: "A", CorrelationId: "req-001")
        {
            SortBy = "Age",
            SortDescending = false,
            Page = 1,
            PageSize = 100,
        };

        var matched = await fixture.DbContext.Employees
            .ApplyQuery(recordQuery, maxPageSize: 1)
            .Select(e => e.Id)
            .ToArrayAsync();

        Assert.Equal(new[] { 1 }, matched);

        // Readonly record struct with auto-generated init-only Page & PageSize
        var readonlyPaged = new ReadonlyPagedEmployeeFilter(MinAge: 28)
        {
            Page = 1,
            PageSize = 50,
        };
        var clamped = await fixture.DbContext.Employees
            .ApplyFilter(readonlyPaged)
            .OrderBy(e => e.Id)
            .ApplyPaging(readonlyPaged, maxPageSize: 2)
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 1, 2 }, clamped);

        // Extreme Page value does not overflow int multiplication
        var overflowSafe = await fixture.DbContext.Employees
            .OrderBy(e => e.Id)
            .ApplyPaging(new CleanRecordEmployeeQuery { Page = int.MaxValue, PageSize = 10 })
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Empty(overflowSafe);
    }

    [Fact]
    public async Task SortOnlyPagedModel_WorksWithApplyQuery_AndThrowOnUnknownSortFieldEnforcesStrictWhitelist()
    {
        var sortOnly = new StrictSortOnlyPagedQuery
        {
            SortBy = SortOrder.Asc("age"),
            Page = 1,
            PageSize = 2,
        };

        var page1Ids = await fixture.DbContext.Employees
            .ApplyQuery(sortOnly)
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 3, 1 }, page1Ids);

        // ThrowOnUnknownSortField = true throws ArgumentException for unwhitelisted field "Salary"
        Assert.Throws<ArgumentException>(() =>
            fixture.DbContext.Employees.ApplyQuery(new StrictSortOnlyPagedQuery { SortBy = "Salary" }));
    }

    [Fact]
    public async Task StrictSortWhitelist_DisablesAutoEntitySort_AndMultiLevelDefaultSortUsesThenBy()
    {
        var fallbackOrder = await fixture.DbContext.Employees
            .ApplySort(new StrictMultiDefaultSortQuery { SortBy = "Age", SortDescending = false })
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 5, 2, 1, 3, 4 }, fallbackOrder);

        var deptOrder = await fixture.DbContext.Employees
            .Where(e => e.DepartmentId != null)
            .ApplySort(new StrictMultiDefaultSortQuery { SortBy = "dept", SortDescending = true })
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(3, deptOrder[0]);
    }

    [Fact]
    public async Task SplitPartialWithoutBaseListOnFirstPart_AndNavigationFlattening_AndStringEdgeCases_WorkCleanly()
    {
        // Multi-file style partial declaration + flattened DepartmentName -> Department.Name
        await fixture.AssertEmployeeFilterAsync(
            new SplitPartialEmployeeFilter
            {
                MinAge = 30,
                DepartmentName = "Engineering",
            },
            2);

        // Deep navigation flattening: DepartmentCompanyCountry -> Department.Company.Country
        await fixture.AssertEmployeeFilterAsync(
            new FlattenedAndStringEdgeEmployeeFilter
            {
                DepartmentCompanyCountry = "CN",
            },
            1, 2);

        // Annotated property relying on flattened navigation target: DepartmentCompanyTitle -> Department.Company.Title
        await fixture.AssertEmployeeFilterAsync(
            new FlattenedAndStringEdgeEmployeeFilter
            {
                DepartmentCompanyTitle = "globex",
            },
            3);

        // Flattened prefix convention: MinDepartmentId -> Department.Id >= 20
        await fixture.AssertEmployeeFilterAsync(
            new FlattenedAndStringEdgeEmployeeFilter
            {
                MinDepartmentId = 20,
            },
            3, 5);

        // Flattened plural collection with IList<int>: DepartmentIds -> Department.Id IN (10, 30)
        await fixture.AssertEmployeeFilterAsync(
            new FlattenedAndStringEdgeEmployeeFilter
            {
                DepartmentIds = new List<int> { 10, 30 },
            },
            1, 2, 5);

        // StringFilterMode.NotStartsWith & NotEndsWith (including null target Email on Id=4)
        await fixture.AssertEmployeeFilterAsync(
            new FlattenedAndStringEdgeEmployeeFilter
            {
                ExcludedNamePrefix = "A",
                ExcludedEmailSuffix = "@acme.com",
            },
            3, 4, 5);

        // Trim = true + IgnorePolicy = NullOrEmpty must skip whitespace-only input ("   ") rather than matching LIKE '%%'
        await fixture.AssertEmployeeFilterAsync(
            new FlattenedAndStringEdgeEmployeeFilter
            {
                TrimmedNullOrEmptyName = "   ",
                DepartmentCompanyCountry = "CN",
            },
            1, 2);
    }

    [Fact]
    public async Task FilterOptions_TopLevelOr_AndCaseInsensitiveDefault_AndFilterFieldInheritsDefaultStringMode()
    {
        await fixture.AssertEmployeeFilterAsync(
            new TopLevelOrAndCaseInsensitiveFilter
            {
                NameTerm = "ALICE",
                Age = 41,
            },
            1, 4);

        // Empty TopLevelOr filter still matches all entities (consistent between Apply, ToExpression, and IsMatch)
        await fixture.AssertEmployeeFilterAsync(
            new TopLevelOrAndCaseInsensitiveFilter(),
            1, 2, 3, 4, 5);
    }

    [Fact]
    public async Task RangeAndCustomFilter_InsideOrGroup_PreserveAtomicRangeAndCustomGrouping()
    {
        await fixture.AssertEmployeeFilterAsync(
            new RangeAndCustomInOrGroupFilter
            {
                SalaryBand = (25000m, 30000m),
                IncludeSuspended = true,
            },
            2, 3);
    }

    [Fact]
    public async Task RangeFilter_WithDatePrecisionDay_CoversFullEndDay_AndThreeArgCollectionFilterWorks()
    {
        await fixture.AssertEmployeeFilterAsync(
            new DatePrecisionRangeAndCollectionOverloadFilter
            {
                HiredDayRange = (new DateTime(2025, 3, 15, 0, 0, 0), new DateTime(2025, 3, 15, 0, 0, 0)),
            },
            1, 2);

        await fixture.AssertEmployeeFilterAsync(
            new DatePrecisionRangeAndCollectionOverloadFilter
            {
                TagPrefix = "cs",
            },
            1, 5);
    }

    [Fact]
    public void IsMatch_EnumerableExtensions_AndSortOrderParser_HandleEdgeCasesSafely()
    {
        var filter = new DatePrecisionRangeAndCollectionOverloadFilter { TagPrefix = "cs" };
        Assert.Throws<ArgumentNullException>(() => filter.IsMatch(null!));

        // Raw POCO with null Tags collection does not throw in IsMatch
        var rawPocoWithNullTags = new EmployeeEntity { Id = 99, Tags = null! };
        Assert.False(filter.IsMatch(rawPocoWithNullTags));
        Assert.True(new DatePrecisionRangeAndCollectionOverloadFilter { ExcludedTag = "cs" }.IsMatch(rawPocoWithNullTags));

        // EnumerableExtensions in-memory filtering & paging
        var pagedIds = fixture.InMemoryEmployees
            .ApplyFilter(new SplitPartialEmployeeFilter { MinAge = 28 })
            .ApplyPaging(new CleanRecordEmployeeQuery { Page = 2, PageSize = 2 })
            .Select(e => e.Id)
            .ToArray();
        Assert.Equal(new[] { 4, 5 }, pagedIds);

        // SortOrder.Parse / TryParse / validation
        var parsed = SortOrder.Parse(" -createdAt , customer.name:asc , status   DESC ");
        Assert.Equal(
            new[]
            {
                new SortItem("createdAt", true),
                new SortItem("customer.name", false),
                new SortItem("status", true),
            },
            parsed);

        Assert.True(SortOrder.TryParse("age", out var single, defaultDescending: true));
        Assert.Equal(new[] { new SortItem("age", true) }, single);
        Assert.False(SortOrder.TryParse("age:invalid", out _));
        Assert.False(SortOrder.TryParse("age,", out _));
        Assert.Throws<ArgumentException>(() => SortOrder.Asc("bad;field"));

        // ExpressionCombiner fluent chaining
        Expression<Func<EmployeeEntity, bool>> isYoung = e => e.Age < 25;
        Expression<Func<EmployeeEntity, bool>> isSenior = e => e.Age >= 40;
        var combined = isYoung.Or(isSenior)!.Not();
        var ids = fixture.DbContext.Employees.Where(combined).OrderBy(e => e.Id).Select(e => e.Id).ToArray();
        Assert.Equal(new[] { 1, 2, 5 }, ids);
    }
}
