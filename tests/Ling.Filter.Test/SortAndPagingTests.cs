using Ling.Filter.Test.Common;
using Ling.Filter.Test.Filters;
using Microsoft.EntityFrameworkCore;

namespace Ling.Filter.Test;

public sealed class SortAndPagingTests(SqliteTestFixture fixture) : IClassFixture<SqliteTestFixture>
{
    [Fact]
    public async Task ApplySort_UsesDefaultSort_WhenSortByIsNullWhitespaceOrUnknownField_AndThrowsOnMalformedSyntax()
    {
        var defaultIds = await fixture.DbContext.Employees
            .ApplySort(new SortedPagedEmployeeQuery())
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 4, 2, 5, 1, 3 }, defaultIds);

        // Syntactically valid but unknown field falls back to [DefaultSort] by default
        var unknownIds = await fixture.DbContext.Employees
            .ApplySort(new SortedPagedEmployeeQuery { SortBy = "UnknownColumn" })
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 4, 2, 5, 1, 3 }, unknownIds);

        // Syntactically malformed SortBy (such as injection payloads, invalid directions, empty comma segments) throws FormatException
        Assert.Throws<FormatException>(() =>
            fixture.DbContext.Employees.ApplySort(new SortedPagedEmployeeQuery { SortBy = "NonAllowedInjection; DROP TABLE" }));
        Assert.Throws<FormatException>(() =>
            fixture.DbContext.Employees.ApplySort(new SortedPagedEmployeeQuery { SortBy = "Age upward" }));
        Assert.Throws<FormatException>(() =>
            fixture.DbContext.Employees.ApplySort(new SortedPagedEmployeeQuery { SortBy = "Age," }));
        Assert.Throws<FormatException>(() =>
            fixture.DbContext.Employees.ApplySort(new SortedPagedEmployeeQuery { SortBy = "-Age desc" }));
    }

    [Fact]
    public async Task ApplySort_SupportsSingleAndMultiFieldSortExpressions_AndSortOrderBuilder()
    {
        var ageAsc = await fixture.DbContext.Employees
            .ApplySort(new SortedPagedEmployeeQuery { SortBy = "aGe", SortDescending = false })
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 3, 1, 5, 2, 4 }, ageAsc);

        var deptFiltered = await fixture.DbContext.Employees
            .Where(e => e.DepartmentId != null)
            .ApplySort(new SortedPagedEmployeeQuery { SortBy = "DEPTNAME", SortDescending = true })
            .Select(e => e.Id)
            .ToArrayAsync();

        Assert.Equal(3, deptFiltered[0]);
        Assert.Equal(5, deptFiltered[1]);

        // Multi-field SQL style: "Status asc, Age desc" -> Draft(5), Active(2[35], 1[28]), Suspended(3), Archived(4)
        var multiSqlIds = await fixture.DbContext.Employees
            .ApplySort(new SortedPagedEmployeeQuery { SortBy = "Status asc, Age desc" })
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 5, 2, 1, 3, 4 }, multiSqlIds);

        // Multi-field prefix style: "+Status, -Age" -> identical ordering
        var multiPrefixIds = await fixture.DbContext.Employees
            .ApplySort(new SortedPagedEmployeeQuery { SortBy = "+Status, -Age" })
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 5, 2, 1, 3, 4 }, multiPrefixIds);

        // Multi-field colon style: "Status:asc, Age:desc" -> identical ordering
        var multiColonIds = await fixture.DbContext.Employees
            .ApplySort(new SortedPagedEmployeeQuery { SortBy = "Status:asc, Age:desc" })
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 5, 2, 1, 3, 4 }, multiColonIds);

        // Fluent SortOrder builder with implicit string conversion
        var builderIds = await fixture.DbContext.Employees
            .ApplySort(new SortedPagedEmployeeQuery
            {
                SortBy = SortOrder.Asc(nameof(EmployeeEntity.Status)).ThenDesc(nameof(EmployeeEntity.Age)),
            })
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 5, 2, 1, 3, 4 }, builderIds);

        // SortOrder.From(IEnumerable<SortItem>) converting structured multi-field list to single SortBy string
        SortItem[] gridSorts =
        [
            ("Status", false),
            new SortItem("Age", Descending: true),
        ];
        var fromListIds = await fixture.DbContext.Employees
            .ApplySort(new SortedPagedEmployeeQuery { SortBy = SortOrder.From(gridSorts) })
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 5, 2, 1, 3, 4 }, fromListIds);
    }

    [Fact]
    public async Task ApplyQuery_CombinesFilterSortAndPagingInOrder()
    {
        var queryModel = new SortedPagedEmployeeQuery
        {
            MinAge = 28,
            SortBy = "Age",
            SortDescending = false,
            Page = 2,
            PageSize = 2,
        };

        var ids = await fixture.DbContext.Employees
            .ApplyQuery(queryModel)
            .Select(e => e.Id)
            .ToArrayAsync();

        Assert.Equal(new[] { 2, 4 }, ids);

        queryModel.Page = 0;
        var firstPageIds = await fixture.DbContext.Employees
            .ApplyQuery(queryModel)
            .Select(e => e.Id)
            .ToArrayAsync();

        Assert.Equal(new[] { 1, 5 }, firstPageIds);
    }
}
