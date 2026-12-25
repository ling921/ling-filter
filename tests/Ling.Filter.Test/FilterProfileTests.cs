using System.Linq.Expressions;
using Ling.Filter;
using Ling.Filter.Test.Common;
using Microsoft.EntityFrameworkCore;

namespace Ling.Filter.Test;

// 1. Contract-style partial DTO: knows NOTHING about EmployeeEntity; SortBy/SortDescending/Page/PageSize auto-generated!
public sealed partial class ContractEmployeeQuery : ISortFilter, IPagedFilter
{
    public string? Keyword { get; set; }

    public string? DepartmentName { get; set; }

    public ValueRange<decimal>? SalaryRange { get; set; }

    public DateTime? HiredDate { get; set; }

    public bool? IsTerminated { get; set; }

    public string? ClientTraceId { get; set; }

    public bool OnlyHighEarners { get; set; }
}

// 2. Non-partial DTO implementing ISortFilter & IPagedFilter manually (zero LF0001!)
public sealed class ManualEmployeeQuery : ISortFilter, IPagedFilter
{
    public int? MinAge { get; set; }

    public string? SortBy { get; set; }

    public bool SortDescending { get; set; }

    public int? Page { get; set; }

    public int? PageSize { get; set; }
}

// 3. 100% pure POCO with zero Ling.Filter interfaces or attributes!
public sealed class PurePocoEmployeeQuery
{
    public int? MinAge { get; set; }

    public string? SortBy { get; set; }

    public bool SortDescending { get; set; }

    public int? Page { get; set; }

    public int? PageSize { get; set; }
}

// 4. Entity with [FilterIgnore] on sensitive column
public sealed class SecretAccountEntity
{
    public int Id { get; set; }

    public string Username { get; set; } = string.Empty;

    [FilterIgnore]
    public string PasswordHash { get; set; } = string.Empty;
}

public sealed partial class SecretAccountFilter : IFilterable<SecretAccountEntity>, ISortable<SecretAccountEntity>
{
    public string? Username { get; set; }

    [FilterIgnore]
    public string? PasswordHash { get; set; }
}

[FilterProfile(typeof(ContractEmployeeQuery), typeof(EmployeeEntity))]
[DefaultSort(nameof(EmployeeEntity.Status), Descending = false)]
[DefaultSort(nameof(EmployeeEntity.Age), Descending = true)]
[SortField("deptName", "Department.Name")]
[MultiFieldFilter(nameof(EmployeeEntity.Name), nameof(EmployeeEntity.Email), Trim = true, CaseInsensitive = true, Member = nameof(ContractEmployeeQuery.Keyword))]
[DateFilter(DatePrecision.Day, nameof(EmployeeEntity.HiredAt), Member = nameof(ContractEmployeeQuery.HiredDate))]
[NullCheckFilter(nameof(EmployeeEntity.TerminatedAt), Member = nameof(ContractEmployeeQuery.IsTerminated))]
[FilterIgnore(nameof(ContractEmployeeQuery.ClientTraceId))]
[FilterIgnore(nameof(ContractEmployeeQuery.OnlyHighEarners))]
public static partial class ContractEmployeeQueryProfile
{
    [CustomFilter]
    private static Expression<Func<EmployeeEntity, bool>>? FilterHighEarners(ContractEmployeeQuery filter)
    {
        return filter.OnlyHighEarners ? e => e.Salary >= 25000m : null;
    }
}

[FilterProfile(typeof(ManualEmployeeQuery), typeof(EmployeeEntity))]
[DefaultSort(nameof(EmployeeEntity.Age), Descending = false)]
public static partial class ManualEmployeeQueryProfile;

[FilterProfile(typeof(PurePocoEmployeeQuery), typeof(EmployeeEntity))]
[DefaultSort(nameof(EmployeeEntity.Age), Descending = true)]
public static partial class PurePocoEmployeeQueryProfile;

public sealed class FilterProfileTests(SqliteTestFixture fixture) : IClassFixture<SqliteTestFixture>
{
    [Fact]
    public async Task FilterProfile_GeneratesFullQueryableAndInMemoryExtensions_WithClassLevelOverridesAndStaticCustomFilter()
    {
        var dto = new ContractEmployeeQuery
        {
            Keyword = "  acme  ",
            DepartmentName = "Engineering",
            SalaryRange = (18000m, 30000m),
            HiredDate = new DateTime(2025, 3, 15),
            IsTerminated = false,
            ClientTraceId = "ignored-trace-123",
            OnlyHighEarners = true,
            SortBy = SortOrder.Asc("deptName").ThenDesc(nameof(EmployeeEntity.Age)),
            Page = 1,
            PageSize = 10,
        };

        // EF Core IQueryable via generated extension methods
        var sqlIds = await fixture.DbContext.Employees
            .ApplyQuery(dto, maxPageSize: 50)
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 2 }, sqlIds);

        // ToExpression
        var exprIds = await fixture.DbContext.Employees
            .Where(ContractEmployeeQueryProfile.ToExpression(dto))
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 2 }, exprIds);

        // Native IsMatch & IEnumerable.ApplyFilter
        var inMemoryIds = fixture.InMemoryEmployees
            .ApplyFilter(dto)
            .Select(e => e.Id)
            .ToArray();
        Assert.Equal(new[] { 2 }, inMemoryIds);
        Assert.True(dto.IsMatch(fixture.InMemoryEmployees.Single(e => e.Id == 2)));
        Assert.False(dto.IsMatch(fixture.InMemoryEmployees.Single(e => e.Id == 1)));

        // Null filter safely returns query unchanged
        var allCount = await fixture.DbContext.Employees
            .ApplyQuery((ContractEmployeeQuery?)null)
            .CountAsync();
        Assert.Equal(5, allCount);
    }

    [Fact]
    public async Task NonPartialManualDto_AndPurePocoDto_WorkSeamlesslyWithFilterProfile()
    {
        var manual = new ManualEmployeeQuery
        {
            MinAge = 28,
            SortBy = "Age asc",
            Page = 2,
            PageSize = 2,
        };

        var manualIds = await fixture.DbContext.Employees
            .ApplyQuery(manual)
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 2, 4 }, manualIds);

        var poco = new PurePocoEmployeeQuery
        {
            MinAge = 28,
            Page = 1,
            PageSize = 2,
        };

        // Pure POCO uses DefaultSort Age DESC -> 4(41), 2(35), 5(30), 1(28) -> Page 1 Size 2 = [4, 2]
        var pocoIds = await fixture.DbContext.Employees
            .ApplyQuery(poco)
            .Select(e => e.Id)
            .ToArrayAsync();
        Assert.Equal(new[] { 4, 2 }, pocoIds);
    }

    [Fact]
    public void EntityFilterIgnore_ProtectsSensitiveEntityPropertyFromAutoSorting()
    {
        var accounts = new[]
        {
            new SecretAccountEntity { Id = 1, Username = "bob", PasswordHash = "zzz" },
            new SecretAccountEntity { Id = 2, Username = "alice", PasswordHash = "aaa" },
        };

        // PasswordHash is marked [FilterIgnore] on SecretAccountEntity -> cannot be sorted by SortBy = "PasswordHash"
        var result = accounts.AsQueryable()
            .ApplySort(new SecretAccountFilter { SortBy = "PasswordHash" })
            .Select(a => a.Id)
            .ToArray();
        Assert.Equal(new[] { 1, 2 }, result);

        // Non-ignored Username still sorts normally
        var sortedByUsername = accounts.AsQueryable()
            .ApplySort(new SecretAccountFilter { SortBy = "Username" })
            .Select(a => a.Id)
            .ToArray();
        Assert.Equal(new[] { 2, 1 }, sortedByUsername);
    }
}
