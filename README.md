# Ling.Filter

English | [简体中文](README.zh-CN.md)

[![Build](https://github.com/ling921/ling-filter/actions/workflows/test.yml/badge.svg)](https://github.com/ling921/ling-filter/actions/workflows/test.yml)
[![NuGet](https://img.shields.io/nuget/v/Ling.Filter.svg)](https://www.nuget.org/packages/Ling.Filter/)

`Ling.Filter` is a zero-reflection, compile-time strongly-typed LINQ `Expression<Func<TEntity, bool>>`, EF Core `IQueryable<TEntity>`, and in-memory `IsMatch` filter, multi-field sort, and pagination source generator, with built-in Roslyn analyzers and code fixes.

## Installation

```shell
dotnet add package Ling.Filter
```

The package bundles the runtime contracts (`IFilterable<TEntity>`, `ISortable<TEntity>`, `IPagedFilter`, `ValueRange<T>`, `SortOrder`, and filter attributes) together with the incremental source generator, Roslyn analyzers, and code fixes.

## Features

- **Zero Reflection & Native AOT Ready**: Uses Roslyn `IIncrementalGenerator` to emit native closure-parameterized LINQ expressions for EF Core SQL translation alongside pure C# short-circuit `IsMatch(entity)` methods for zero-interpreter in-memory filtering.
- **Zero Boilerplate & First-Class `record` Support**:
  - `SortBy`, `SortDescending`, `Page`, and `PageSize` are **automatically synthesized** on `partial` models when omitted (or customizable when explicitly declared).
  - Positional `record` and `record struct` models work out of the box **without** requiring verbose `[property: ...]` attribute targets.
- **Rich Conventions & Declarative Annotations**:
  - **Smart conventions & navigation flattening**: Same-name equality, `MinXxx`/`MaxXxx`/`StartXxx`/`EndXxx`/`XxxFrom`/`XxxTo`, plural `InFilter`, `XxxRange`, and automatic PascalCase single-navigation flattening (e.g., `CustomerCity` -> `Customer.City`, `MinCustomerAge` -> `Customer.Age >=`).
  - **Ergonomic ranges**: `ValueRange.Between(100m, 500m)` type inference and direct tuple implicit conversions `(100m, 500m)` / `(100m, null)` / `Tuple.Create(...)`, plus `DatePrecision` expansion.
  - **String filtering**: `Equals`, `NotEquals`, `Contains`, `NotContains`, `StartsWith`, `EndsWith`, `NotStartsWith`, `NotEndsWith`, `Trim`, `CaseInsensitive`, and blank-string ignore policies.
  - **Index-friendly (Sargable) date precision**: Expands `Year`, `Month`, `Day`, `Hour`, `Minute`, and `Second` into half-open `[start, end)` intervals instead of wrapping columns in SQL functions.
  - **Specification Pattern Ready**: Built-in `HasActiveFilter` short-circuit state awareness, composable `And` / `Or` / `Not` combinators (including ad-hoc `Expression<Func<TEntity, bool>>` overloads), and **nested child `IFilterable<TChild>`** filters for both single navigations and multi-condition `[CollectionFilter]` sub-queries.
  - **Multi-field, grouping & collections**: `[MultiFieldFilter]`, `[FilterGroup]`, `[InFilter]` / `[NotInFilter]`, `[CollectionFilter]` (`Any`, `All`, `None` — single field or nested child `IFilterable<TElement>`), `[NullCheckFilter]`, `[FlagsFilter]`, and `[CustomFilter]`.
  - **Zero-allocation single & multi-field dynamic sorting**: Single `ISortable<TEntity>` contract natively parses `"status asc, createdAt desc"`, `"-createdAt,id"`, and `"status:asc,createdAt:desc"`, with fluent `SortOrder` / `SortItem` builders and strict syntax validation.
- **Compile-Time Safety**: Ships with Roslyn analyzers (`LF0001`–`LF0012`) and IDE quick fixes (`CodeFixProvider`).

## Quick Start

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

    // Automatically flattened to Customer.City!
    public string? CustomerCity { get; set; }

    public ValueRange<decimal>? TotalAmount { get; set; }

    [DateFilter(DatePrecision.Day, nameof(Order.CreatedAt))]
    public DateTime? CreatedDate { get; set; }

    public OrderStatus[]? Statuses { get; set; }

    [CollectionFilter(nameof(Order.Items), CollectionQuantifier.Any, nameof(OrderItem.SkuCode), StringMode = StringFilterMode.StartsWith)]
    public string? ItemSkuPrefix { get; set; }

    [NullCheckFilter(nameof(Order.ShippedAt))]
    public bool? IsShipped { get; set; }

    // SortBy, SortDescending, Page, and PageSize are automatically generated!
}

var filter = new OrderFilter
{
    Keyword = "Alice",
    CustomerCity = "Shanghai",
    TotalAmount = (100m, 500m), // or ValueRange.Between(100m, 500m)
    SortBy = SortOrder.Asc("customerName").ThenDesc(nameof(Order.CreatedAt)), // or "-CreatedAt, customerName"
    Page = 1,
    PageSize = 20,
};

// 1. One-call EF Core IQueryable<Order> filtering, multi-field sorting, and pagination:
var orders = await dbContext.Orders
    .ApplyQuery(filter, maxPageSize: 100)
    .ToListAsync();

// 2. Expression<Func<Order, bool>> for Repository / Specification composition:
Expression<Func<Order, bool>> predicate = filter.ToExpression();

// 3. Zero-expression-compilation in-memory matching (Native AOT friendly):
bool matched = filter.IsMatch(orders[0]);
var memoryFiltered = cachedOrders.ApplyFilter(filter);
```

Positional `record` models are equally concise—no `property:` attribute prefix required:

```csharp
public partial record UserQuery(
    [StringFilter(StringFilterMode.Contains)] string? Name = null,
    string? DepartmentName = null,
    ValueRange<int>? AgeRange = null)
    : IFilterable<User>, ISortable<User>, IPagedFilter;
```

### Specification Composition (`HasActiveFilter`, `And` / `Or` / `Not`) & Nested Child Filters

Combine reusable filter specifications dynamically without losing zero-reflection `IsMatch` or SQL translation, and nest `IFilterable<TChild>` models directly on single navigations or `[CollectionFilter]` child collections:

```csharp
// 1. Dynamic Specification Composition (And / Or / Not + ad-hoc expressions)
var spec = new OrderStatusSpec(OrderStatus.Paid)
    .And(new HighValueOrderSpec(500m))
    .Or(o => o.Customer != null && o.Customer.IsVip)
    .And(new OrderStatusSpec(OrderStatus.Cancelled).Not());

if (spec.HasActiveFilter)
{
    var results = await dbContext.Orders.ApplyFilter(spec).ToListAsync();
}

// 2. Nested Child Filters (Single Navigation + Multi-Condition Collection Quantifier)
public partial class CustomerFilter : IFilterable<Customer>
{
    [StringFilter(StringFilterMode.Contains)]
    public string? Name { get; set; }
    public bool? IsVip { get; set; }
}

public partial class OrderItemFilter : IFilterable<OrderItem>
{
    [StringFilter(StringFilterMode.StartsWith)]
    public string? SkuCode { get; set; }
    public int? MinQuantity { get; set; }
}

public partial class OrderAggregateFilter : IFilterable<Order>
{
    // Automatically composes CustomerFilter onto Order.Customer
    public CustomerFilter? Customer { get; set; }

    // Multi-condition child collection filter: o.Items.Any(item => item.SkuCode.StartsWith(...) && item.Quantity >= ...)
    [CollectionFilter(nameof(Order.Items), CollectionQuantifier.Any)]
    public OrderItemFilter? MatchingItem { get; set; }
}
```

### Layered / Cross-Assembly Architecture (`[FilterProfile]`)

When your query DTO lives in a `Contracts` assembly where domain entities are not visible, implement entity-agnostic `ISortFilter` / `IPagedFilter` (mark `partial` for automatic property synthesis, or omit `partial` to implement manually) — or use a pure POCO — and bind it in the `Application` / `Infrastructure` layer with `[FilterProfile]`:

```csharp
// 1. Contracts assembly (no entity reference required):
public partial class OrderQueryDto : ISortFilter, IPagedFilter
{
    public string? Keyword { get; set; }
    public string? CustomerCity { get; set; }
    public ValueRange<decimal>? TotalAmount { get; set; }
    public DateTime? CreatedDate { get; set; }
}

// 2. Application / Infrastructure assembly:
[FilterProfile(typeof(OrderQueryDto), typeof(Order))]
[DefaultSort(nameof(Order.CreatedAt), Descending = true)]
[MultiFieldFilter(nameof(Order.OrderNo), "Customer.Name", Member = nameof(OrderQueryDto.Keyword))]
[DateFilter(DatePrecision.Day, nameof(Order.CreatedAt), Member = nameof(OrderQueryDto.CreatedDate))]
public static partial class OrderFilterProfile;

// 3. Usage (identical fluent experience):
var orders = await dbContext.Orders.ApplyQuery(queryDto).ToListAsync();
```

## Filter Attributes & Helpers

| Attribute / Type | Purpose |
| --- | --- |
| `[StringFilter]` | String matching mode (`Contains`, `StartsWith`, `EndsWith`, `NotStartsWith`, `NotEndsWith`, `Equals`, etc.), trimming, case sensitivity, and ignore policy. |
| `[CompareFilter]` | Explicit comparison operator (`Equal`, `NotEqual`, `GreaterThan`, `GreaterThanOrEqual`, `LessThan`, `LessThanOrEqual`). |
| `[RangeFilter]` / `ValueRange` / `ValueRange<T>` | Closed or half-open interval filtering with type-inferred `ValueRange.Between(...)`, tuple implicit conversions `(min, max)`, and optional `DatePrecision`. |
| `[DateFilter]` | Sargable `[start, end)` range expansion for `Year`, `Month`, `Day`, `Hour`, `Minute`, and `Second`. |
| `[MultiFieldFilter]` | Matches a single value against multiple entity or navigation properties (`OR` / `AND`). |
| `[FilterGroup]` | Groups multiple filter properties or custom methods into a parenthesized logical sub-expression. |
| `[InFilter]` / `[NotInFilter]` | Collection containment checks (`Contains` / `!Contains`). |
| `[CollectionFilter]` | Navigation collection quantifiers (`Any`, `All`, `None`). |
| `[NullCheckFilter]` | `== null` / `!= null` checks driven by a `bool` or `bool?` property. |
| `[FlagsFilter]` | Bitwise flag matching (`HasAll`, `HasAny`, `Exact`, `HasNone`). |
| `[CustomFilter]` | Escape hatch for custom `Expression<Func<TEntity, bool>>?` filter methods (supports `Group`). |
| `[SortField]` / `[DefaultSort]` / `SortOrder` | Maps allowed sort keys to entity/navigation paths, sets multi-level default ordering (`OrderBy`/`ThenBy`), and converts multi-field sort criteria into `SortBy`. |
| `[FilterOptions]` / `[FilterIgnore]` | Configures type-level logic, navigation flattening, string/sort whitelist options, or excludes unmapped DTO properties. |

## Diagnostics

| ID | Summary |
| --- | --- |
| `LF0001` | Filter, sortable, or synthesized paged type (and any containing types) must be declared `partial` and non-generic. |
| `LF0002` | Specified target property or navigation path does not exist or is inaccessible on the target entity. |
| `LF0003` | Filter attribute is applied to an incompatible DTO property or record parameter type. |
| `LF0004` | Filter property/parameter type cannot be compared with the mapped target entity property type. |
| `LF0005` | Public readable property or positional record parameter is unmapped and lacks `[FilterIgnore]`. |
| `LF0006` | Method marked with `[CustomFilter]` has an invalid signature. |
| `LF0007` | `[CollectionFilter]` target navigation property is not a collection or element property path is invalid. |
| `LF0008` | Conflicting filter attributes are applied to the same property or positional record parameter. |
| `LF0009` | `[MultiFieldFilter]` specifies no target fields. |
| `LF0010` | `[SortField]` or `[DefaultSort]` targets a non-sortable collection or complex navigation object. |
| `LF0011` | Multiple `[FilterProfile]` classes target the same `(ModelType, EntityType)` pair. |
| `LF0012` | Class-level filter attribute on `[FilterProfile]` has a missing or invalid `Member`, or `Member` is set on a property-level attribute. |

## Sample

- **[EF Core & SQLite Multi-Scenario Sample](samples/Ling.Filter.Sample)** — Showcases 4 real-world usage patterns with parameterized SQL and `IsMatch` verification:
  1. **Model-Driven (`OrderFilter`)**: `MultiFieldFilter`, navigation flattening (`CustomerCity`), tuple `ValueRange<T>`, `DateFilter`, `CollectionFilter`, `NullCheckFilter`, multi-field `SortOrder`, and auto-generated sort/paging properties.
  2. **Layered / Cross-Assembly (`OrderQueryDto` + `[FilterProfile]`)**: Entity-agnostic `ISortFilter` / `IPagedFilter` DTO in `Ling.Filter.Sample.Contracts` bound via static `OrderQueryProfile`, including `HasActiveFilter()`.
  3. **Positional `record` + Specification Composition**: `And` / `Or` / `Not` and ad-hoc lambda composition on concise positional `record` specs.
  4. **Nested Aggregate Root & Multi-Condition Collection Filtering**: Composing `CustomerFilter` (`IFilterable<Customer>`) and `OrderItemFilter` (`IFilterable<OrderItem>`) inside `OrderAggregateFilter`.
  Run: `dotnet run --project samples/Ling.Filter.Sample`

## Development

- Build: `dotnet build Ling.Filter.slnx`
- Test: `dotnet test Ling.Filter.slnx`
- Pack: `dotnet pack src/Ling.Filter/Ling.Filter.csproj -c Release`

## Contributing

Issues and pull requests are welcome. Please include tests for behavior changes.

## License

[MIT](LICENSE)
