# Kibo.TestingFramework

A reusable testing SDK for the Kibo Fulfillment API. Provides a clean, maintainable foundation for integration tests with built-in observability.

## Architecture

```
Kibo.TestingFramework/
├── Client/
│   └── KiboApiClient.cs       ← Centralized HTTP client with logging, timing, correlation
├── Builders/
│   └── OrderBuilder.cs        ← Fluent builders for Order and LineItem test data
├── Models/
│   ├── Order.cs               ← Shared DTOs for request/response serialization
│   └── ApiResponse.cs         ← Typed response wrapper with diagnostics metadata
└── Utilities/
    └── Poller.cs              ← Generic async polling utility (replaces Thread.Sleep)
```

## Key Components

### KiboApiClient
- Manages HttpClient lifecycle and disposal
- Base URL configurable via constructor, `KIBO_API_BASE_URL` env var, or defaults to localhost:5000
- Automatic tenant header injection (opt-out per request for auth testing)
- Built-in timing capture on every request
- Optional request/response logging (toggle via constructor or `KIBO_ENABLE_LOGGING` env var)
- Optional correlation ID generation (`KIBO_ENABLE_CORRELATION` env var)

### OrderBuilder / LineItemBuilder
- Fluent API with sensible defaults — valid order with zero configuration
- Random data generation for realistic test data
- Supports explicit line items for edge case testing

### Poller
- Generic `WaitUntilAsync<T>` with configurable interval and timeout
- Returns immediately when condition is met
- Descriptive TimeoutException with last observed state and attempt count
- Supports CancellationToken for cooperative cancellation

## Quick Start

```csharp
using Kibo.TestingFramework.Client;
using Kibo.TestingFramework.Builders;
using Kibo.TestingFramework.Models;
using Kibo.TestingFramework.Utilities;

// Create a client
var client = new KiboApiClient(enableLogging: true);

// Build test data
var order = new OrderBuilder().WithCustomerEmail("test@kibo.com").WithItems(2).Build();

// Make API calls
var response = await client.PostAsync<Order>("/v1/orders", order);
Console.WriteLine($"Status: {response.StatusCode}, Time: {response.ElapsedMs}ms");

// Poll for async state changes
var ready = await Poller.WaitUntilAsync(
    action: () => client.GetAsync<Order>($"/v1/orders/{response.Data.Id}"),
    condition: r => r.Data?.Status == "ReadyForFulfillment"
);
```

## Configuration

| Environment Variable | Purpose | Default |
|---|---|---|
| `KIBO_API_BASE_URL` | API base URL | `http://localhost:5000` |
| `KIBO_ENABLE_LOGGING` | Enable request/response logging | `false` |
| `KIBO_ENABLE_CORRELATION` | Enable correlation ID headers | `false` |
