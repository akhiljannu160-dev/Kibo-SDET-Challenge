using Kibo.TestingFramework.Models;

namespace Kibo.TestingFramework.Builders;

/// <summary>
/// Fluent builder for constructing Order payloads in tests.
/// 
/// Supports:
/// - Sensible defaults (produces a valid order with zero configuration)
/// - Random data generation for realistic test data
/// - Chainable API for expressive, one-line test data construction
/// - Custom line items via the LineItemBuilder for fine-grained control
/// 
/// Usage:
///   var order = new OrderBuilder().WithItems(2).Build();                    // minimal
///   var order = new OrderBuilder().WithCustomerEmail("x@y.com").Build();    // custom email
///   var order = new OrderBuilder().WithLineItems(customItem).Build();       // explicit items
/// </summary>
public class OrderBuilder
{
    private string _customerEmail = $"test+{Guid.NewGuid():N}@kibo.com";
    private string _tenantId = "tenant-test-default";
    private List<LineItem>? _lineItems;

    /// <summary>Sets the customer email address on the order.</summary>
    public OrderBuilder WithCustomerEmail(string email)
    {
        _customerEmail = email;
        return this;
    }

    /// <summary>Sets the tenant ID (used for metadata, not the header — header is set on the client).</summary>
    public OrderBuilder ForTenant(string tenantId)
    {
        _tenantId = tenantId;
        return this;
    }

    /// <summary>
    /// Generates the specified number of random line items using LineItemBuilder.
    /// Each item gets a random SKU, quantity (1-5), and unit price ($1-$100).
    /// </summary>
    public OrderBuilder WithItems(int count)
    {
        _lineItems = Enumerable.Range(1, count)
            .Select(_ => LineItemBuilder.Random().Build())
            .ToList();
        return this;
    }

    /// <summary>
    /// Sets explicit line items on the order (overrides WithItems).
    /// Pass zero items to simulate an empty lineItems array.
    /// </summary>
    public OrderBuilder WithLineItems(params LineItem[] items)
    {
        _lineItems = items.ToList();
        return this;
    }

    /// <summary>
    /// Builds the Order object. If no line items were specified, generates one random item.
    /// The result is ready to be serialized and sent to POST /v1/orders.
    /// </summary>
    public Order Build()
    {
        return new Order
        {
            CustomerEmail = _customerEmail,
            TenantId = _tenantId,
            LineItems = _lineItems ?? new List<LineItem> { LineItemBuilder.Random().Build() }
        };
    }
}

/// <summary>
/// Fluent builder for constructing LineItem objects with sensible defaults and randomization.
/// </summary>
public class LineItemBuilder
{
    private static readonly Random Rng = new();

    private string _productCode = $"SKU-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";
    private int _quantity = 1;
    private decimal _unitPrice = 10.00m;

    /// <summary>
    /// Creates a LineItemBuilder pre-populated with random but realistic values.
    /// ProductCode: SKU-XXX, Quantity: 1-5, UnitPrice: $1.00-$99.99
    /// </summary>
    public static LineItemBuilder Random()
    {
        return new LineItemBuilder
        {
            _productCode = $"SKU-{Rng.Next(100, 999)}",
            _quantity = Rng.Next(1, 6),
            _unitPrice = Math.Round((decimal)(Rng.NextDouble() * 99 + 1), 2)
        };
    }

    /// <summary>Sets the product SKU code.</summary>
    public LineItemBuilder WithProductCode(string code)
    {
        _productCode = code;
        return this;
    }

    /// <summary>Sets the order quantity for this item.</summary>
    public LineItemBuilder WithQuantity(int quantity)
    {
        _quantity = quantity;
        return this;
    }

    /// <summary>Sets the per-unit price.</summary>
    public LineItemBuilder WithUnitPrice(decimal price)
    {
        _unitPrice = price;
        return this;
    }

    /// <summary>Builds the LineItem with the configured values.</summary>
    public LineItem Build()
    {
        return new LineItem
        {
            ProductCode = _productCode,
            Quantity = _quantity,
            UnitPrice = _unitPrice
        };
    }
}
