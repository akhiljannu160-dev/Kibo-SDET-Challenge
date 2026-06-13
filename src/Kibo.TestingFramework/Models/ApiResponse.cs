namespace Kibo.TestingFramework.Models;

/// <summary>
/// Wraps an HTTP API response with diagnostics metadata.
/// Provides typed deserialization, timing capture, and full request/response logging
/// for test observability without requiring manual instrumentation per test.
/// </summary>
/// <typeparam name="T">The expected deserialized response body type.</typeparam>
public class ApiResponse<T>
{
    /// <summary>HTTP status code returned by the server.</summary>
    public int StatusCode { get; set; }

    /// <summary>Deserialized response body (null if deserialization fails or status is non-success).</summary>
    public T? Data { get; set; }

    /// <summary>Raw response body as a string, useful for debugging unexpected responses.</summary>
    public string? RawBody { get; set; }

    /// <summary>Elapsed time in milliseconds for the HTTP round-trip. Always captured.</summary>
    public long ElapsedMs { get; set; }

    /// <summary>
    /// Full formatted request log (method, URL, headers, body).
    /// Only populated when logging is enabled.
    /// </summary>
    public string? RequestLog { get; set; }

    /// <summary>
    /// Full formatted response log (status, headers, body).
    /// Only populated when logging is enabled.
    /// </summary>
    public string? ResponseLog { get; set; }

    /// <summary>
    /// Unique correlation ID sent with this request via the x-correlation-id header.
    /// Useful for tracing a test's requests through server-side logs.
    /// </summary>
    public string? CorrelationId { get; set; }
}
