# Ling.Filter

[English](README.md) | 简体中文

[![Build](https://github.com/ling921/ling-filter/actions/workflows/test.yml/badge.svg)](https://github.com/ling921/ling-filter/actions/workflows/test.yml)
[![NuGet](https://img.shields.io/nuget/v/Ling.Filter.svg)](https://www.nuget.org/packages/Ling.Filter/)

`Ling.Filter` 是一个零反射、编译期强类型的 LINQ `Expression<Func<TEntity, bool>>`、EF Core `IQueryable<TEntity>` 与原生内存 `IsMatch` 查询筛选、多字段动态排序、分页增量源生成器，内置完整的 Roslyn 编译期分析器与一键代码修复。

## 安装

```shell
dotnet add package Ling.Filter
```

包内已包含运行时契约（`IFilterable<TEntity>`、`ISortable<TEntity>`、`IPagedFilter`、`ValueRange<T>`、`SortOrder` 与筛选特性），以及内置的增量源生成器、Roslyn 分析器和代码修复提供程序。

## 核心特性

- **零反射 & 原生支持 Native AOT**：基于 Roslyn `IIncrementalGenerator` 编译期直接生成局部变量闭包 Lambda（100% 支持 EF Core SQL 参数化与查询计划缓存），并同时生成纯 C# 短路 `IsMatch(entity)` 方法用于零解释开销的内存过滤。
- **零样板代码 & 一等公民 `record` 支持**：
  - 实现 `ISortable<TEntity>` 或 `IPagedFilter` 时，若未手写 `SortBy`、`SortDescending`、`Page`、`PageSize`，源生成器**自动按需合成**（也可显式声明以自定义默认值或特性）。
  - 完整支持位置 `record` 与 `record struct`，主构造参数可直接标记筛选特性，**无需书写冗长的 `[property: ...]` 前缀**。
- **完备的筛选能力与约定优于配置**：
  - **智能命名约定与导航属性扁平化**：同名相等、`MinXxx`/`MaxXxx`/`StartXxx`/`EndXxx`/`XxxFrom`/`XxxTo`、复数集合 `IN`、`XxxRange`，以及自动单引用导航扁平化（如 `CustomerCity` 自动映射 `Customer.City`、`MinCustomerAge` 自动映射 `Customer.Age >=`，编译期防环防歧义、零运行时开销）。
  - **简洁区间筛选**：静态类 `ValueRange.Between(100m, 500m)` 自动推断泛型，并支持 `(100m, 500m)` / `(100m, null)` / `Tuple.Create(...)` 隐式转换与 `DatePrecision` 日期区间展开。
  - **字符串匹配**：`Equals`、`NotEquals`、`Contains`、`NotContains`、`StartsWith`、`EndsWith`、`NotStartsWith`、`NotEndsWith`，支持 `Trim`、`CaseInsensitive` 与空白忽略策略。
  - **索引友好（Sargable）日期精度匹配**：`Year`、`Month`、`Day`、`Hour`、`Minute`、`Second` 精度自动展开为 `[start, end)` 区间查询，避免数据库列函数导致索引失效。
  - **Specification 模式增强**：内置 `HasActiveFilter` 短路激活状态感知、可组合的 `And` / `Or` / `Not` 组合子（含临时 `Expression<Func<TEntity, bool>>` 重载），以及支持单引用导航与多条件 `[CollectionFilter]` 子查询的**嵌套子过滤器（`IFilterable<TChild>`）**。
  - **组合条件、集合与逃生舱**：`[MultiFieldFilter]`、`[FilterGroup]`、`[InFilter]` / `[NotInFilter]`、`[CollectionFilter]`（`Any` / `All` / `None`，支持单字段或嵌套子 `IFilterable<TElement>`）、`[NullCheckFilter]`、`[FlagsFilter]`、`[CustomFilter]`。
  - **零分配单字段与多字段动态排序**：单一 `ISortable<TEntity>` 接口原生解析 `"status asc, createdAt desc"`、`"-createdAt,id"`、`"status:asc,createdAt:desc"` 等多字段排序表达式，配套 `SortOrder` / `SortItem` 构建器将多列排序一键转为 `SortBy`，并对非法语法严格抛出 `FormatException`。
- **编译期防呆校验**：内置 `LF0001`–`LF0012` 诊断分析器与 `CodeFixProvider`（自动补全 `partial`、在常规属性或 `record` 参数上一键添加 `[FilterIgnore]`）。

## 快速开始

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

    // 自动按扁平化约定映射至 Customer.City！
    public string? CustomerCity { get; set; }

    public ValueRange<decimal>? TotalAmount { get; set; }

    [DateFilter(DatePrecision.Day, nameof(Order.CreatedAt))]
    public DateTime? CreatedDate { get; set; }

    public OrderStatus[]? Statuses { get; set; }

    [CollectionFilter(nameof(Order.Items), CollectionQuantifier.Any, nameof(OrderItem.SkuCode), StringMode = StringFilterMode.StartsWith)]
    public string? ItemSkuPrefix { get; set; }

    [NullCheckFilter(nameof(Order.ShippedAt))]
    public bool? IsShipped { get; set; }

    // SortBy、SortDescending、Page、PageSize 已由源生成器自动补齐！
}

var filter = new OrderFilter
{
    Keyword = "Alice",
    CustomerCity = "Shanghai",
    TotalAmount = (100m, 500m), // 或 ValueRange.Between(100m, 500m)
    SortBy = SortOrder.Asc("customerName").ThenDesc(nameof(Order.CreatedAt)), // 或 "-CreatedAt, customerName"
    Page = 1,
    PageSize = 20,
};

// 1. 在 EF Core IQueryable<Order> 上一站式应用筛选、多字段排序与分页：
var orders = await dbContext.Orders
    .ApplyQuery(filter, maxPageSize: 100)
    .ToListAsync();

// 2. 获取 Expression<Func<Order, bool>> 用于 Repository / Specification 模式：
Expression<Func<Order, bool>> predicate = filter.ToExpression();

// 3. 零表达式编译的原生内存匹配（适配 Native AOT / 缓存过滤）：
bool matched = filter.IsMatch(orders[0]);
var memoryFiltered = cachedOrders.ApplyFilter(filter);
```

位置 `record` 模型同样开箱即用，无需书写 `property:` 特性目标前缀：

```csharp
public partial record UserQuery(
    [StringFilter(StringFilterMode.Contains)] string? Name = null,
    string? DepartmentName = null,
    ValueRange<int>? AgeRange = null)
    : IFilterable<User>, ISortable<User>, IPagedFilter;
```

### Specification 组合（`HasActiveFilter`、`And` / `Or` / `Not`）与嵌套子过滤器

动态组合可复用的筛选规约（同时完整保留 SQL 翻译与零表达式编译的 `IsMatch`），并可在单引用导航或 `[CollectionFilter]` 集合属性上直接嵌套子实体的 `IFilterable<TChild>` 过滤器：

```csharp
// 1. 动态规约组合（And / Or / Not + 临时 Lambda 表达式）
var spec = new OrderStatusSpec(OrderStatus.Paid)
    .And(new HighValueOrderSpec(500m))
    .Or(o => o.Customer != null && o.Customer.IsVip)
    .And(new OrderStatusSpec(OrderStatus.Cancelled).Not());

if (spec.HasActiveFilter)
{
    var results = await dbContext.Orders.ApplyFilter(spec).ToListAsync();
}

// 2. 嵌套子过滤器（单引用导航 + 多条件子集合量词过滤）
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
    // 自动将 CustomerFilter 组合至 Order.Customer
    public CustomerFilter? Customer { get; set; }

    // 多条件子集合过滤：o.Items.Any(item => item.SkuCode.StartsWith(...) && item.Quantity >= ...)
    [CollectionFilter(nameof(Order.Items), CollectionQuantifier.Any)]
    public OrderItemFilter? MatchingItem { get; set; }
}
```

### 分层 / 跨程序集架构（`[FilterProfile]`）

当查询 DTO 位于 `Contracts` 契约项目、无法引用领域实体时，可仅实现无实体依赖的 `ISortFilter` / `IPagedFilter`（加 `partial` 自动合成属性，不加 `partial` 则自行实现）或纯 POCO，并在实体可见的 `Application` / `Infrastructure` 层使用 `[FilterProfile]` 静态绑定：

```csharp
// 1. Contracts 契约层（完全不依赖实体）：
public partial class OrderQueryDto : ISortFilter, IPagedFilter
{
    public string? Keyword { get; set; }
    public string? CustomerCity { get; set; }
    public ValueRange<decimal>? TotalAmount { get; set; }
    public DateTime? CreatedDate { get; set; }
}

// 2. Application / Infrastructure 实现层：
[FilterProfile(typeof(OrderQueryDto), typeof(Order))]
[DefaultSort(nameof(Order.CreatedAt), Descending = true)]
[MultiFieldFilter(nameof(Order.OrderNo), "Customer.Name", Member = nameof(OrderQueryDto.Keyword))]
[DateFilter(DatePrecision.Day, nameof(Order.CreatedAt), Member = nameof(OrderQueryDto.CreatedDate))]
public static partial class OrderFilterProfile;

// 3. 业务调用（与单项目体验完全一致）：
var orders = await dbContext.Orders.ApplyQuery(queryDto).ToListAsync();
```

## 筛选特性与辅助类型一览

| 特性 / 类型 | 用途 |
| --- | --- |
| `[StringFilter]` | 字符串匹配模式（`Contains`、`StartsWith`、`EndsWith`、`NotStartsWith`、`NotEndsWith`、`Equals` 等）、去除首尾空白、大小写敏感度与空白忽略策略。 |
| `[CompareFilter]` | 显式比较运算符（`Equal`、`NotEqual`、`GreaterThan`、`GreaterThanOrEqual`、`LessThan`、`LessThanOrEqual`）。 |
| `[RangeFilter]` / `ValueRange` / `ValueRange<T>` | 闭区间或半开区间筛选，支持 `ValueRange.Between(...)` 泛型推断、`(min, max)` 元组隐式转换与可选 `DatePrecision` 日期精度。 |
| `[DateFilter]` | 按 `Year`、`Month`、`Day`、`Hour`、`Minute`、`Second` 展开为索引友好的 `[start, end)` 区间查询。 |
| `[MultiFieldFilter]` | 将单个输入值同时匹配多个本表或导航属性（`OR` / `AND`）。 |
| `[FilterGroup]` | 将多个筛选属性或自定义方法组合为带括号的逻辑子表达式。 |
| `[InFilter]` / `[NotInFilter]` | 集合包含 / 排除检查（`Contains` / `!Contains`）。 |
| `[CollectionFilter]` | 导航集合量词过滤（`Any`、`All`、`None`）。 |
| `[NullCheckFilter]` | 由 `bool` 或 `bool?` 属性驱动的 `== null` / `!= null` 空值检查。 |
| `[FlagsFilter]` | 位标志枚举匹配（`HasAll`、`HasAny`、`Exact`、`HasNone`）。 |
| `[CustomFilter]` | 自定义 `Expression<Func<TEntity, bool>>?` 筛选方法的逃生舱（支持 `Group` 分组）。 |
| `[SortField]` / `[DefaultSort]` / `SortOrder` | 将允许的排序键映射到实体或导航路径，配置单级/多级默认排序（`OrderBy`/`ThenBy`），并将结构化多列排序转为 `SortBy`。 |
| `[FilterOptions]` / `[FilterIgnore]` | 配置类型级组合逻辑、导航扁平化、字符串与排序白名单选项，或显式忽略未映射的 DTO 属性/参数。 |

## 编译期诊断

| 诊断 ID | 说明 |
| --- | --- |
| `LF0001` | 筛选、排序或自动合成分页类型（及其所有包含类型）必须声明为 `partial` 且非泛型。 |
| `LF0002` | 指定的目标属性或导航路径在目标实体上不存在或不可访问。 |
| `LF0003` | 筛选特性应用在了不兼容的 DTO 属性或 `record` 参数类型上。 |
| `LF0004` | 筛选属性/参数类型无法与映射的目标实体属性类型进行比较。 |
| `LF0005` | 筛选模型上的公开可读属性或位置 `record` 参数未能映射到实体属性，且未标记 `[FilterIgnore]`。 |
| `LF0006` | 标记了 `[CustomFilter]` 的方法签名无效。 |
| `LF0007` | `[CollectionFilter]` 指定的导航属性不是集合，或元素属性路径无效。 |
| `LF0008` | 同一属性或位置 `record` 参数上同时标记了相互冲突的筛选特性。 |
| `LF0009` | `[MultiFieldFilter]` 未指定任何目标字段。 |
| `LF0010` | `[SortField]` 或 `[DefaultSort]` 指向了不可排序的集合或复杂导航实体对象。 |
| `LF0011` | 同一编译单元内存在多个针对相同 `(ModelType, EntityType)` 的 `[FilterProfile]` 实现。 |
| `LF0012` | `[FilterProfile]` 类级筛选特性缺失或指定了不存在的 `Member`，或在普通属性级特性上误设了 `Member`。 |

## 示例

- **[EF Core & SQLite 多场景示例](samples/Ling.Filter.Sample)** — 演示 4 种典型业务场景，并打印生成的参数化 SQL 与 `IsMatch` 一致性校验：
  1. **模型驱动（`OrderFilter`）**：`MultiFieldFilter`、导航扁平化（`CustomerCity`）、元组 `ValueRange<T>`、`DateFilter`、`CollectionFilter`、`NullCheckFilter`、`SortOrder` 多字段动态排序与自动生成的排序/分页属性。
  2. **分层 / 跨程序集（`OrderQueryDto` + `[FilterProfile]`）**：契约层无实体依赖的 `ISortFilter` / `IPagedFilter` DTO 通过静态 `OrderQueryProfile` 绑定，并演示 `HasActiveFilter()`。
  3. **位置 `record` + 规约组合**：在极简位置 `record` 规约上演示 `And` / `Or` / `Not` 与临时表达式组合。
  4. **聚合根嵌套与多条件子集合过滤**：在 `OrderAggregateFilter` 中嵌套 `CustomerFilter`（`IFilterable<Customer>`）与 `OrderItemFilter`（`IFilterable<OrderItem>`）。
  运行：`dotnet run --project samples/Ling.Filter.Sample`

## 开发

- 构建：`dotnet build Ling.Filter.slnx`
- 测试：`dotnet test Ling.Filter.slnx`
- 打包：`dotnet pack src/Ling.Filter/Ling.Filter.csproj -c Release`

## 参与贡献

欢迎提交 Issue 或 Pull Request。行为变更请同时补充对应测试。

## 协议

[MIT](LICENSE)
