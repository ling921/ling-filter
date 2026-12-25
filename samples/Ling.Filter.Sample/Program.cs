using Ling.Filter;
using Ling.Filter.Sample;
using Ling.Filter.Sample.Contracts.Models;
using Ling.Filter.Sample.Contracts.Queries;
using Ling.Filter.Sample.Profiles;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

using var connection = new SqliteConnection("DataSource=:memory:");
await connection.OpenAsync();

var options = new DbContextOptionsBuilder<SampleDbContext>()
    .UseSqlite(connection)
    .Options;

await using var db = new SampleDbContext(options);
await db.Database.EnsureCreatedAsync();

var alice = new Customer { Name = "Alice Chen", Email = "alice@example.com", City = "Shanghai" };
var bob = new Customer { Name = "Bob Wang", Email = "bob@example.com", City = "Beijing" };

db.Orders.AddRange(
    new Order
    {
        OrderNo = "ORD-2026-001",
        TotalAmount = 299.50m,
        Status = OrderStatus.Shipped,
        CreatedAt = new DateTime(2026, 11, 18, 9, 30, 0),
        ShippedAt = new DateTime(2026, 11, 18, 12, 0, 0),
        Customer = alice,
        Items =
        [
            new OrderItem { SkuCode = "PRO-KB-01", Quantity = 2 },
            new OrderItem { SkuCode = "STD-PAD-09", Quantity = 1 },
        ],
    },
    new Order
    {
        OrderNo = "ORD-2026-002",
        TotalAmount = 89.00m,
        Status = OrderStatus.Paid,
        CreatedAt = new DateTime(2026, 11, 18, 10, 15, 0),
        Customer = bob,
        Items =
        [
            new OrderItem { SkuCode = "PRO-MS-02", Quantity = 1 },
        ],
    },
    new Order
    {
        OrderNo = "ORD-2026-003",
        TotalAmount = 520.00m,
        Status = OrderStatus.Pending,
        CreatedAt = new DateTime(2026, 11, 19, 14, 0, 0),
        Customer = alice,
        Items =
        [
            new OrderItem { SkuCode = "STD-CABLE-05", Quantity = 5 },
        ],
    });

await db.SaveChangesAsync();

// ============================================================================
// Scenario 1: Model-Driven Filter + Multi-Field SortOrder + HasActiveFilter
// ============================================================================
Console.WriteLine("=== Scenario 1: Model-Driven (IFilterable<Order> + ISortable<Order> + IPagedFilter) ===");
var filter = new OrderFilter
{
    Keyword = "Alice",
    CustomerCity = "Shanghai",
    TotalAmount = (100m, 500m),
    CreatedDate = new DateTime(2026, 11, 18),
    Statuses = [OrderStatus.Paid, OrderStatus.Shipped],
    ItemSkuPrefix = "PRO-",
    IsShipped = true,
    SortBy = SortOrder.Asc("customerName").ThenDesc(nameof(Order.CreatedAt)),
    Page = 1,
    PageSize = 10,
};

Console.WriteLine($"HasActiveFilter: {filter.HasActiveFilter}");
var query1 = db.Orders.Include(o => o.Customer).ApplyQuery(filter, maxPageSize: 50);
Console.WriteLine(query1.ToQueryString());
foreach (var o in await query1.ToListAsync())
{
    Console.WriteLine($"  -> {o.OrderNo} | {o.Customer?.Name} ({o.Customer?.City}) | {o.TotalAmount:C} | IsMatch={filter.IsMatch(o)}");
}

// ============================================================================
// Scenario 2: Cross-Assembly Layered [FilterProfile] with Entity-Agnostic DTO
// ============================================================================
Console.WriteLine("\n=== Scenario 2: Cross-Assembly [FilterProfile] (Entity-Agnostic OrderQueryDto) ===");
var dto = new OrderQueryDto
{
    Keyword = "Alice",
    CustomerCity = "Shanghai",
    TotalAmount = ValueRange.FromMin(200m),
    IsShipped = true,
    ClientCorrelationId = "req-ignored",
    SortBy = "-CreatedAt, Id",
    Page = 1,
    PageSize = 5,
};

Console.WriteLine($"Profile HasActiveFilter: {dto.HasActiveFilter()}");
var query2 = db.Orders.Include(o => o.Customer).ApplyQuery(dto);
foreach (var o in await query2.ToListAsync())
{
    Console.WriteLine($"  -> {o.OrderNo} | {o.Customer?.Name} | {o.TotalAmount:C} | IsMatch={dto.IsMatch(o)}");
}

// ============================================================================
// Scenario 3: Positional Record Specifications + And / Or / Not Composition
// ============================================================================
Console.WriteLine("\n=== Scenario 3: Specification Composition (And / Or / Not) & In-Memory IsMatch ===");
var paidOrShipped = new OrderStatusSpec([OrderStatus.Paid, OrderStatus.Shipped]);
var highValue = new HighValueOrderSpec(MinTotalAmount: 200m);
var composedSpec = paidOrShipped.And(highValue).Or(o => o.Status == OrderStatus.Pending);

var specResults = await db.Orders
    .ApplyFilter(composedSpec)
    .OrderBy(o => o.OrderNo)
    .ToListAsync();
Console.WriteLine($"Composed Spec Matched ({specResults.Count}): {string.Join(", ", specResults.Select(o => o.OrderNo))}");

var allOrdersInMemory = await db.Orders.Include(o => o.Customer).Include(o => o.Items).ToListAsync();
var memoryMatched = allOrdersInMemory.ApplyFilter(composedSpec).Select(o => o.OrderNo);
Console.WriteLine($"In-Memory ApplyFilter Matched: {string.Join(", ", memoryMatched)}");

// ============================================================================
// Scenario 4: Nested Aggregate Root & Multi-Condition Child Collection Filter
// ============================================================================
Console.WriteLine("\n=== Scenario 4: Nested Child Filters (CustomerFilter + Multi-Condition OrderItemFilter) ===");
var aggregateFilter = new OrderAggregateFilter
{
    Customer = new CustomerFilter { Name = "alice", City = "Shanghai" },
    MatchingItem = new OrderItemFilter { SkuPrefix = "PRO-", MinQuantity = 2 },
};

var query4 = db.Orders.Include(o => o.Customer).Include(o => o.Items).ApplyFilter(aggregateFilter);
Console.WriteLine(query4.ToQueryString());
foreach (var o in await query4.ToListAsync())
{
    Console.WriteLine($"  -> {o.OrderNo} | {o.Customer?.Name} | Items={o.Items.Count} | IsMatch={aggregateFilter.IsMatch(o)}");
}
