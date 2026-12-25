using Ling.Filter;

namespace Ling.Filter.Sample.Contracts.Models;

/// <summary>
/// Reusable positional record specification filtering orders by status list.
/// </summary>
public sealed partial record OrderStatusSpec(OrderStatus[]? Statuses = null) : IFilterable<Order>;

/// <summary>
/// Reusable positional record specification filtering high-value orders.
/// </summary>
public sealed partial record HighValueOrderSpec(decimal? MinTotalAmount = null) : IFilterable<Order>;

/// <summary>
/// Reusable child filter for <see cref="Customer"/>.
/// </summary>
public sealed partial class CustomerFilter : IFilterable<Customer>
{
    [StringFilter(StringFilterMode.Contains, CaseInsensitive = true)]
    public string? Name { get; set; }

    public string? City { get; set; }
}

/// <summary>
/// Reusable child filter for <see cref="OrderItem"/> supporting multi-condition collection filtering.
/// </summary>
public sealed partial class OrderItemFilter : IFilterable<OrderItem>
{
    [StringFilter(StringFilterMode.StartsWith, nameof(OrderItem.SkuCode))]
    public string? SkuPrefix { get; set; }

    public int? MinQuantity { get; set; }
}

/// <summary>
/// Aggregate root filter composing <see cref="CustomerFilter"/> (single navigation)
/// and <see cref="OrderItemFilter"/> (multi-condition child collection <c>Any</c>).
/// </summary>
public sealed partial class OrderAggregateFilter : IFilterable<Order>
{
    public CustomerFilter? Customer { get; set; }

    [CollectionFilter(nameof(Order.Items), CollectionQuantifier.Any)]
    public OrderItemFilter? MatchingItem { get; set; }
}
