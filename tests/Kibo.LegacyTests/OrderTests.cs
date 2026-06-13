using Kibo.TestingFramework.Builders;
using Kibo.TestingFramework.Client;
using Kibo.TestingFramework.Models;
using Kibo.TestingFramework.Utilities;

namespace Kibo.LegacyTests;

/// <summary>
/// Core order API tests — refactored from the legacy test suite.
/// 
/// Improvements over the original:
///   ✓ Single shared KiboApiClient with DelegatingHandler pipeline
///   ✓ Base URL externalized via environment variable / constructor
///   ✓ Tenant header logic centralized in the client
///   ✓ Unique tenant per test class for parallel execution isolation
///   ✓ OrderBuilder replaces inline JSON strings
///   ✓ Poller replaces Thread.Sleep(6000) for async status transitions
///   ✓ Console diagnostics automatically shown by xUnit on test failure
/// </summary>
public class OrderTests : IDisposable
{
    // Logging enabled — xUnit captures console output and shows it on test failure
    // Unique tenant per test class prevents data leakage in parallel execution
    private readonly KiboApiClient _client = new(enableLogging: true);

    [Fact]
    public async Task CreateOrder_ReturnsSuccess()
    {
        // Arrange: build a valid order using the fluent builder
        var order = new OrderBuilder()
            .WithCustomerEmail("john.doe@example.com")
            .WithItems(1)
            .Build();

        // Act
        var response = await _client.PostAsync<Order>("/v1/orders", order);

        // Assert — diagnostics auto-surface via console if this fails
        Assert.Equal(201, response.StatusCode);
        Assert.NotNull(response.Data);
        Assert.Equal("Pending", response.Data.Status);
        Assert.NotEqual(Guid.Empty, response.Data.Id);
    }

    [Fact]
    public async Task CreateOrder_WithoutTenantHeader_Returns401()
    {
        // Arrange
        var order = new OrderBuilder()
            .WithCustomerEmail("no-tenant@example.com")
            .WithItems(1)
            .Build();

        // Act: explicitly omit the tenant header to test auth gate
        var response = await _client.PostAsync<Order>("/v1/orders", order, includeTenant: false);

        // Assert
        Assert.Equal(401, response.StatusCode);
    }

    [Fact]
    public async Task GetOrder_AfterCreation_StatusBecomesReadyForFulfillment()
    {
        // Arrange: create an order that will transition to ReadyForFulfillment after ~5s
        var order = new OrderBuilder()
            .WithCustomerEmail("status-check@example.com")
            .WithItems(1)
            .Build();

        var createResponse = await _client.PostAsync<Order>("/v1/orders", order);
        Assert.Equal(201, createResponse.StatusCode);
        Assert.NotNull(createResponse.Data);
        var orderId = createResponse.Data.Id;

        // Act: poll until status transitions (replaces brittle Thread.Sleep)
        var readyOrder = await Poller.WaitUntilAsync(
            action: () => _client.GetAsync<Order>($"/v1/orders/{orderId}"),
            condition: r => r.Data != null && r.Data.Status == "ReadyForFulfillment",
            interval: TimeSpan.FromMilliseconds(500),
            timeout: TimeSpan.FromSeconds(15)
        );

        // Assert
        Assert.NotNull(readyOrder.Data);
        Assert.Equal("ReadyForFulfillment", readyOrder.Data.Status);
    }

    [Fact]
    public async Task GetOrder_WithInvalidId_Returns404()
    {
        // Act: request an order that doesn't exist
        var invalidId = Guid.NewGuid();
        var response = await _client.GetAsync<Order>($"/v1/orders/{invalidId}");

        // Assert
        Assert.Equal(404, response.StatusCode);
    }

    public void Dispose()
    {
        _client.Dispose();
    }
}
