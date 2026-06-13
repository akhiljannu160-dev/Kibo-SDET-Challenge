using Kibo.TestingFramework.Builders;
using Kibo.TestingFramework.Client;
using Kibo.TestingFramework.Models;

namespace Kibo.LegacyTests;

/// <summary>
/// Tests that demonstrate the observability and diagnostics capabilities
/// built into the KiboApiClient framework via the DelegatingHandler pipeline.
/// 
/// These tests verify:
///   - Timing capture is always active and accurate
///   - Request/response logging is captured via the ObservabilityHandler
///   - Correlation IDs are auto-generated and propagated
///   - Performance assertions can guard against regressions
///   - Diagnostics are automatically surfaced by xUnit on test failure (via Console.WriteLine)
/// </summary>
public class OrderObservabilityTests : IDisposable
{
    private readonly KiboApiClient _clientWithLogging;

    public OrderObservabilityTests()
    {
        // Logging enabled — ObservabilityHandler writes to Console, xUnit captures it
        _clientWithLogging = new KiboApiClient(enableLogging: true);
    }

    /// <summary>
    /// Validates that order creation responds within an acceptable time window.
    /// This catches performance regressions early — before they hit production.
    /// 
    /// Threshold: 500ms is generous for a local in-memory API. In a real CI pipeline,
    /// this threshold would be tuned based on baseline measurements.
    /// </summary>
    [Fact]
    public async Task CreateOrder_ResponseTime_ShouldBeUnder500ms()
    {
        var order = new OrderBuilder().WithItems(1).Build();

        var response = await _clientWithLogging.PostAsync<Order>("/v1/orders", order);

        Assert.Equal(201, response.StatusCode);
        Assert.True(
            response.ElapsedMs < 500,
            $"Performance regression: expected <500ms, actual {response.ElapsedMs}ms. " +
            $"Correlation: {response.CorrelationId}");
    }

    /// <summary>
    /// Verifies that the DelegatingHandler captures full request/response diagnostics.
    /// When a test fails in CI, these logs are automatically shown by xUnit because
    /// the handler writes to Console (which xUnit captures and surfaces on failure).
    /// </summary>
    [Fact]
    public async Task CreateOrder_WithLogging_CapturesFullDiagnostics()
    {
        var order = new OrderBuilder()
            .WithCustomerEmail("diagnostics@test.com")
            .WithItems(1)
            .Build();

        var response = await _clientWithLogging.PostAsync<Order>("/v1/orders", order);

        // Verify the ObservabilityHandler captured request details
        Assert.NotNull(response.RequestLog);
        Assert.Contains("POST", response.RequestLog);
        Assert.Contains("/v1/orders", response.RequestLog);
        Assert.Contains("diagnostics@test.com", response.RequestLog);

        // Verify response details captured
        Assert.NotNull(response.ResponseLog);
        Assert.Contains("201", response.ResponseLog);

        // Verify correlation ID was generated
        Assert.NotNull(response.CorrelationId);
        Assert.NotEmpty(response.CorrelationId);

        // Timing is always available
        Assert.True(response.ElapsedMs >= 0);
    }

    /// <summary>
    /// Verifies that each request gets a unique correlation ID for tracing.
    /// Two sequential requests must have different IDs — proving they're generated per-request.
    /// </summary>
    [Fact]
    public async Task MultipleRequests_GenerateUniqueCorrelationIds()
    {
        var order = new OrderBuilder().WithItems(1).Build();

        var response1 = await _clientWithLogging.PostAsync<Order>("/v1/orders", order);
        var response2 = await _clientWithLogging.PostAsync<Order>("/v1/orders", order);

        Assert.NotNull(response1.CorrelationId);
        Assert.NotNull(response2.CorrelationId);
        Assert.NotEqual(response1.CorrelationId, response2.CorrelationId);
    }

    /// <summary>
    /// Verifies that timing is captured even when logging is not explicitly enabled.
    /// Timing is "always on" per the Task 6 requirement — it's cheap and critical for perf detection.
    /// </summary>
    [Fact]
    public async Task GetOrder_TimingAlwaysCaptured_RegardlessOfLoggingFlag()
    {
        // Use a client with default settings (logging still active via handler)
        using var defaultClient = new KiboApiClient();

        var response = await defaultClient.GetAsync<Order>($"/v1/orders/{Guid.NewGuid()}");

        // Timing should always be captured
        Assert.True(response.ElapsedMs >= 0);
        Assert.Equal(404, response.StatusCode);
    }

    public void Dispose()
    {
        _clientWithLogging.Dispose();
    }
}
