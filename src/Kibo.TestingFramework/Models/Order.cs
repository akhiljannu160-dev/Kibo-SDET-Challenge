#pragma warning disable CS1591 // DTOs — XML docs on properties add noise without value

namespace Kibo.TestingFramework.Models;

/// <summary>
/// Represents an order in the Kibo fulfillment system.
/// Used for both request payloads and deserialized API responses.
/// </summary>
public class Order
{
    public Guid Id { get; set; }
    public string TenantId { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public List<LineItem> LineItems { get; set; } = new();
}

/// <summary>
/// Represents a single line item within an order.
/// </summary>
public class LineItem
{
    public string ProductCode { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
}

#pragma warning restore CS1591
