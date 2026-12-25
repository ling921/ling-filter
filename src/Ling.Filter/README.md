# Ling.Filter

[Project documentation](https://github.com/ling921/ling-filter#readme) | [简体中文](https://github.com/ling921/ling-filter/blob/master/src/Ling.Filter/README.zh-CN.md)

`Ling.Filter` is a zero-reflection, compile-time strongly-typed LINQ `Expression<Func<TEntity, bool>>`, EF Core `IQueryable<TEntity>`, and in-memory `IsMatch` filter, multi-field sort, and pagination source generator, with bundled Roslyn analyzers and code fixes.

## Installation

```shell
dotnet add package Ling.Filter
```

## Quick Start

Mark your filter DTO or `record` as `partial` and implement `IFilterable<TEntity>`, `ISortable<TEntity>`, and/or `IPagedFilter` (`SortBy`, `SortDescending`, `Page`, and `PageSize` are synthesized automatically when omitted):

```csharp
using System.Linq.Expressions;
using Ling.Filter;

[DefaultSort(nameof(Order.CreatedAt), Descending = true)]
[DefaultSort(nameof(Order.Id))]
[SortField("customerName", "Customer.Name")]
public partial class OrderFilter : IFilterable<Order>, ISortable<Order>, IPagedFilter
{
    [MultiFieldFilter(nameof(Order.OrderNo), "Customer.Name")]
    public string? Keyword { get; set; }

    // Automatically flattened to Customer.City
    public string? CustomerCity { get; set; }

    public ValueRange<decimal>? TotalAmount { get; set; }

    [DateFilter(DatePrecision.Day, nameof(Order.CreatedAt))]
    public DateTime? CreatedDate { get; set; }

    public OrderStatus[]? Statuses { get; set; }

    [CollectionFilter(nameof(Order.Items), CollectionQuantifier.Any, nameof(OrderItem.SkuCode), StringMode = StringFilterMode.StartsWith)]
    public string? ItemSkuPrefix { get; set; }

    [NullCheckFilter(nameof(Order.ShippedAt))]
    public bool? IsShipped { get; set; }
}
```

Apply the filter to `IQueryable<TEntity>`, compose `Expression<Func<TEntity, bool>>`, or evaluate directly in memory:

```csharp
var filter = new OrderFilter
{
    Keyword = "Alice",
    TotalAmount = (100m, 500m), // or ValueRange.Between(100m, 500m)
    SortBy = SortOrder.Asc("customerName").ThenDesc(nameof(Order.CreatedAt)), // or "-CreatedAt, customerName"
    Page = 1,
    PageSize = 20,
};

// EF Core / LINQ IQueryable<TEntity>
var results = await dbContext.Orders
    .ApplyQuery(filter, maxPageSize: 100)
    .ToListAsync();

// Expression tree for Repository / Specification patterns
Expression<Func<Order, bool>> predicate = filter.ToExpression();

// Native AOT friendly, zero-expression-compilation in-memory evaluation
bool isMatch = filter.IsMatch(results[0]);
var memoryMatches = results.ApplyFilter(filter);
```

Positional `record` filters require no `[property: ...]` attribute prefix:

```csharp
public partial record UserQuery(
    [StringFilter(StringFilterMode.Contains)] string? Name = null,
    string? DepartmentName = null)
    : IFilterable<User>, ISortable<User>, IPagedFilter;
```

## Highlights

- **Conventions & Flattening**: Same-name equality, `MinXxx`/`MaxXxx`/`StartXxx`/`EndXxx`/`XxxFrom`/`XxxTo`, plural `InFilter`, `XxxRange`, and PascalCase navigation flattening (`CustomerCity` -> `Customer.City`).
- **`ValueRange` & `[RangeFilter]`**: Type-inferred `ValueRange.Between(...)`, tuple implicit conversions `(min, max)` / `(min, null)`, and `DatePrecision` expansion.
- **`[StringFilter]` & `[DateFilter]`**: `Equals`, `NotEquals`, `Contains`, `NotContains`, `StartsWith`, `EndsWith`, `NotStartsWith`, `NotEndsWith`, `Trim`, `CaseInsensitive`, and Sargable `[start, end)` date buckets.
- **`[MultiFieldFilter]`, `[FilterGroup]` & `[CollectionFilter]`**: Cross-property keyword search, parenthesized `AND`/`OR` groups, and child collection quantifiers (`Any`, `All`, `None` — single field or nested child `IFilterable<TElement>`).
- **Specification Pattern (`HasActiveFilter`, `And` / `Or` / `Not`, Nested Filters)**: Short-circuit `HasActiveFilter` state awareness, composable `And` / `Or` / `Not` combinators (with ad-hoc expression overloads), and nested `IFilterable<TChild>` composition on single navigations and collections.
- **`SortOrder` & `[SortField]` / `[DefaultSort]`**: Single & multi-field dynamic sorting (`"status asc, createdAt desc"`, `"-createdAt,id"`, `SortOrder.From(items)`) with strict syntax validation.
- **Layered / Cross-Assembly (`[FilterProfile]` & `ISortFilter`)**: Keep query DTOs entity-agnostic in contracts projects (optionally `partial` for auto-synthesized `SortBy`/`Page`/`PageSize`) and bind them to entities via `[FilterProfile(typeof(TModel), typeof(TEntity))] public static partial class ...`.
- **Compile-Time Safety (`LF0001`–`LF0012`)**: Validates `partial` hierarchy, target paths, type compatibility, unmapped properties/record parameters, conflicting attributes, sort target types, duplicate profiles, and profile `Member` mappings, with IDE quick fixes.

## License

[MIT](https://github.com/ling921/ling-filter/blob/master/LICENSE)
