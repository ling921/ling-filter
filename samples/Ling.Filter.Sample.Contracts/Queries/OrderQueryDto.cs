using Ling.Filter;

namespace Ling.Filter.Sample.Contracts.Queries;

/// <summary>
/// Entity-agnostic query DTO representing a typical Contracts/Shared assembly model.
/// Notice this file has zero references to domain entities (<c>Order</c>, <c>Customer</c>, or <c>OrderItem</c>).
/// <para>
/// Marking it <see langword="partial"/> allows <c>Ling.Filter</c> to auto-synthesize <c>SortBy</c>,
/// <c>SortDescending</c>, <c>Page</c>, and <c>PageSize</c>.
/// </para>
/// </summary>
public sealed partial class OrderQueryDto : ISortFilter, IPagedFilter
{
    public string? Keyword { get; set; }

    public string? CustomerCity { get; set; }

    public ValueRange<decimal>? TotalAmount { get; set; }

    public DateTime? CreatedDate { get; set; }

    public bool? IsShipped { get; set; }

    public string? ClientCorrelationId { get; set; }
}
