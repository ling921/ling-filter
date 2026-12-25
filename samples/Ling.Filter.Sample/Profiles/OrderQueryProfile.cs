using Ling.Filter;
using Ling.Filter.Sample.Contracts.Models;
using Ling.Filter.Sample.Contracts.Queries;

namespace Ling.Filter.Sample.Profiles;

/// <summary>
/// Cross-assembly external profile binding the entity-agnostic <see cref="OrderQueryDto"/>
/// to the <see cref="Order"/> entity.
/// </summary>
[FilterProfile(typeof(OrderQueryDto), typeof(Order))]
[DefaultSort(nameof(Order.CreatedAt), Descending = true)]
[DefaultSort(nameof(Order.Id))]
[SortField("customerName", "Customer.Name")]
[MultiFieldFilter(nameof(Order.OrderNo), "Customer.Name", "Customer.Email", Trim = true, Member = nameof(OrderQueryDto.Keyword))]
[DateFilter(DatePrecision.Day, nameof(Order.CreatedAt), Member = nameof(OrderQueryDto.CreatedDate))]
[NullCheckFilter(nameof(Order.ShippedAt), Member = nameof(OrderQueryDto.IsShipped))]
[FilterIgnore(nameof(OrderQueryDto.ClientCorrelationId))]
public static partial class OrderQueryProfile;
