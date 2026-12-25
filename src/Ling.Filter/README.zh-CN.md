# Ling.Filter

[项目文档](https://github.com/ling921/ling-filter#readme) | [English](https://github.com/ling921/ling-filter/blob/master/src/Ling.Filter/README.md)

`Ling.Filter` 是一个零反射、编译期强类型的 LINQ `Expression<Func<TEntity, bool>>`、EF Core `IQueryable<TEntity>` 与原生内存 `IsMatch` 查询筛选、多字段动态排序、分页增量源生成器，内置 Roslyn 编译期分析器与代码修复。

## 安装

```shell
dotnet add package Ling.Filter
```

## 快速开始

将筛选 DTO 或 `record` 声明为 `partial` 并实现 `IFilterable<TEntity>`、`ISortable<TEntity>` 和/或 `IPagedFilter`（`SortBy`、`SortDescending`、`Page`、`PageSize` 未声明时由源生成器自动补齐）：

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

    // 自动扁平化映射至 Customer.City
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

一站式应用到 `IQueryable<TEntity>`、生成 `Expression<Func<TEntity, bool>>`，或在内存中零反射直接匹配：

```csharp
var filter = new OrderFilter
{
    Keyword = "Alice",
    TotalAmount = (100m, 500m), // 或 ValueRange.Between(100m, 500m)
    SortBy = SortOrder.Asc("customerName").ThenDesc(nameof(Order.CreatedAt)), // 或 "-CreatedAt, customerName"
    Page = 1,
    PageSize = 20,
};

// EF Core / LINQ IQueryable<TEntity>
var results = await dbContext.Orders
    .ApplyQuery(filter, maxPageSize: 100)
    .ToListAsync();

// 获取表达式树用于 Repository / Specification 模式
Expression<Func<Order, bool>> predicate = filter.ToExpression();

// Native AOT 友好的零表达式编译原生内存匹配
bool isMatch = filter.IsMatch(results[0]);
var memoryMatches = results.ApplyFilter(filter);
```

位置 `record` 模型无需书写 `[property: ...]` 特性目标前缀：

```csharp
public partial record UserQuery(
    [StringFilter(StringFilterMode.Contains)] string? Name = null,
    string? DepartmentName = null)
    : IFilterable<User>, ISortable<User>, IPagedFilter;
```

## 特性与约定

- **智能约定与导航扁平化**：同名相等、`MinXxx`/`MaxXxx`/`StartXxx`/`EndXxx`/`XxxFrom`/`XxxTo`、复数集合 `InFilter`、`XxxRange`，以及单引用导航扁平化（`CustomerCity` -> `Customer.City`）。
- **`ValueRange` 与 `[RangeFilter]`**：支持 `ValueRange.Between(...)` 泛型推断、`(min, max)` / `(min, null)` 元组隐式转换与 `DatePrecision` 日期精度展开。
- **`[StringFilter]` 与 `[DateFilter]`**：支持 `Equals`、`NotEquals`、`Contains`、`NotContains`、`StartsWith`、`EndsWith`、`NotStartsWith`、`NotEndsWith`、`Trim`、`CaseInsensitive`，以及索引友好的 `[start, end)` 日期精度查询。
- **`[MultiFieldFilter]`、`[FilterGroup]` 与 `[CollectionFilter]`**：单关键词多字段匹配、跨属性/自定义方法括号分组，以及子集合量词过滤（`Any`、`All`、`None`，支持单字段或嵌套子 `IFilterable<TElement>`）。
- **Specification 模式增强（`HasActiveFilter`、`And` / `Or` / `Not`、嵌套子过滤器）**：内置 `HasActiveFilter` 短路激活状态感知、可组合的 `And` / `Or` / `Not` 规约组合子（含临时 Lambda 重载），以及单引用导航与子集合上的 `IFilterable<TChild>` 嵌套复用。
- **`SortOrder` 与 `[SortField]` / `[DefaultSort]`**：支持单字段及多字段动态排序（`"status asc, createdAt desc"`、`"-createdAt,id"`、`SortOrder.From(items)`）与严格语法校验。
- **分层与跨程序集（`[FilterProfile]` 与 `ISortFilter`）**：契约层 DTO 无需依赖实体（可选 `partial` 自动合成 `SortBy`/`Page`/`PageSize`），在实现层通过 `[FilterProfile(typeof(TModel), typeof(TEntity))] public static partial class` 生成强类型扩展方法。
- **编译期诊断（`LF0001`–`LF0012`）**：编译期校验 `partial` 层次、实体与导航路径、属性与 `record` 参数类型兼容性、未映射成员、冲突特性、排序目标类型、重复 Profile 与 Profile `Member` 映射，并提供 IDE 一键修复。

## 协议

[MIT](https://github.com/ling921/ling-filter/blob/master/LICENSE)
