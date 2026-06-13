using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Kibo.TestingFramework.Models;

namespace Kibo.TestingFramework.Client;

/// <summary>
/// DelegatingHandler that intercepts all HTTP requests/responses to capture diagnostics.
/// This is the industry-standard .NET middleware pattern for HttpClient pipelines.
/// 
/// Capabilities:
/// - Injects a unique x-correlation-id header on every request (for server-side log tracing)
/// - Captures full request/response details (method, URL, headers, body)
/// - Records elapsed time via Stopwatch
/// - Writes diagnostics to Console when enabled (xUnit auto-captures console output on failure)
/// 
/// Design choice: DelegatingHandler sits in the HTTP pipeline transparently.
/// Tests get self-diagnosing failures without any per-test instrumentation.
/// When a test fails in CI, xUnit dumps captured console output — showing the full
/// request/response that caused the failure.
/// </summary>
internal class ObservabilityHandler : DelegatingHandler
{
    private readonly bool _enableConsoleLogging;

    public ObservabilityHandler(bool enableConsoleLogging)
        : base(new HttpClientHandler())
    {
        _enableConsoleLogging = enableConsoleLogging;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        // 1. Generate correlation ID for every request
        var correlationId = Guid.NewGuid().ToString("N")[..12];
        request.Headers.TryAddWithoutValidation("x-correlation-id", correlationId);

        // 2. Capture request details
        var requestLog = await FormatRequestAsync(request);

        // 3. Time the round-trip
        var stopwatch = Stopwatch.StartNew();
        var response = await base.SendAsync(request, cancellationToken);
        stopwatch.Stop();

        // 4. Capture response details
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        var responseLog = FormatResponse(response, responseBody);

        // 5. Attach diagnostics via custom headers for programmatic access
        response.Headers.TryAddWithoutValidation("X-Kibo-Correlation-Id", correlationId);
        response.Headers.TryAddWithoutValidation("X-Kibo-Elapsed-Ms", stopwatch.ElapsedMilliseconds.ToString());
        response.Headers.TryAddWithoutValidation("X-Kibo-Request-Log", Convert.ToBase64String(Encoding.UTF8.GetBytes(requestLog)));
        response.Headers.TryAddWithoutValidation("X-Kibo-Response-Log", Convert.ToBase64String(Encoding.UTF8.GetBytes(responseLog)));

        // 6. Console output — xUnit captures this and shows it on test failure automatically
        if (_enableConsoleLogging)
        {
            Console.WriteLine($"[{correlationId}] {request.Method} {request.RequestUri} → {(int)response.StatusCode} ({stopwatch.ElapsedMilliseconds}ms)");
            Console.WriteLine($"  Request:  {Truncate(requestLog, 200)}");
            Console.WriteLine($"  Response: {Truncate(responseLog, 200)}");
        }

        return response;
    }

    private static async Task<string> FormatRequestAsync(HttpRequestMessage request)
    {
        var sb = new StringBuilder();
        sb.Append($"{request.Method} {request.RequestUri}");

        foreach (var header in request.Headers)
            sb.Append($" | {header.Key}: {string.Join(", ", header.Value)}");

        if (request.Content != null)
        {
            var body = await request.Content.ReadAsStringAsync();
            if (!string.IsNullOrEmpty(body))
                sb.Append($" | Body: {Truncate(body, 500)}");
        }

        return sb.ToString();
    }

    private static string FormatResponse(HttpResponseMessage response, string body)
    {
        var sb = new StringBuilder();
        sb.Append($"{(int)response.StatusCode} {response.ReasonPhrase}");
        sb.Append($" | Body: {Truncate(body, 500)}");
        return sb.ToString();
    }

    private static string Truncate(string value, int maxLength)
    {
        return value.Length <= maxLength ? value : value[..maxLength] + "...[truncated]";
    }
}

/// <summary>
/// Reusable HTTP client wrapper for the Kibo Fulfillment API.
/// 
/// Architecture: Uses a DelegatingHandler pipeline for observability (industry-standard pattern).
/// The ObservabilityHandler intercepts all HTTP traffic to capture timing, correlation IDs,
/// and full request/response logs — which xUnit automatically surfaces when tests fail.
/// 
/// Configuration hierarchy:
///   1. Constructor parameter (explicit)
///   2. Environment variable (CI/CD friendly)
///   3. Default value (localhost for local dev)
/// 
/// Key design decisions:
/// - DelegatingHandler over inline logging: separates concerns, composable pipeline
/// - Console.WriteLine for diagnostics: xUnit captures stdout and shows it on failure
/// - Correlation IDs always generated: cheap and invaluable for tracing
/// - Timing always captured: negligible overhead, critical for perf regression detection
/// </summary>
public class KiboApiClient : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly string _baseUrl;
    private readonly string _tenantId;
    private readonly bool _enableLogging;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>
    /// Creates a new KiboApiClient with configurable options.
    /// </summary>
    /// <param name="baseUrl">API base URL. Falls back to KIBO_API_BASE_URL env var, then http://localhost:5000.</param>
    /// <param name="tenantId">Tenant identifier sent via x-kibo-tenant header. Unique per test for isolation.</param>
    /// <param name="enableLogging">When true, writes request/response diagnostics to console (visible in xUnit output on failure).</param>
    /// <param name="httpClient">Optional pre-configured HttpClient (useful for integration test hosts).</param>
    public KiboApiClient(
        string? baseUrl = null,
        string? tenantId = null,
        bool enableLogging = false,
        HttpClient? httpClient = null)
    {
        _baseUrl = baseUrl
            ?? Environment.GetEnvironmentVariable("KIBO_API_BASE_URL")
            ?? "http://localhost:5000";

        _tenantId = tenantId ?? $"tenant-{Guid.NewGuid():N}"[..20];
        _enableLogging = enableLogging || Environment.GetEnvironmentVariable("KIBO_ENABLE_LOGGING") == "true";

        if (httpClient != null)
        {
            _httpClient = httpClient;
        }
        else
        {
            // Build HttpClient with the observability handler in the pipeline
            var handler = new ObservabilityHandler(_enableLogging);
            _httpClient = new HttpClient(handler);
        }
    }

    /// <summary>The tenant ID this client sends with requests. Exposed for test coordination.</summary>
    public string TenantId => _tenantId;

    /// <summary>
    /// Sends a POST request with JSON body to the specified path.
    /// </summary>
    /// <typeparam name="T">Expected response body type.</typeparam>
    /// <param name="path">Relative API path (e.g., "/v1/orders").</param>
    /// <param name="body">Object to serialize as JSON request body.</param>
    /// <param name="includeTenant">When false, omits the x-kibo-tenant header (for auth testing).</param>
    public async Task<ApiResponse<T>> PostAsync<T>(string path, object body, bool includeTenant = true)
    {
        var url = BuildUrl(path);
        var json = JsonSerializer.Serialize(body, JsonOptions);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };

        if (includeTenant)
            request.Headers.Add("x-kibo-tenant", _tenantId);

        return await SendAsync<T>(request);
    }

    /// <summary>
    /// Sends a GET request to the specified path.
    /// </summary>
    /// <typeparam name="T">Expected response body type.</typeparam>
    /// <param name="path">Relative API path (e.g., "/v1/orders/{id}").</param>
    /// <param name="includeTenant">When false, omits the x-kibo-tenant header.</param>
    public async Task<ApiResponse<T>> GetAsync<T>(string path, bool includeTenant = true)
    {
        var url = BuildUrl(path);
        var request = new HttpRequestMessage(HttpMethod.Get, url);

        if (includeTenant)
            request.Headers.Add("x-kibo-tenant", _tenantId);

        return await SendAsync<T>(request);
    }

    /// <summary>
    /// Core send method. The ObservabilityHandler in the pipeline captures timing and logs.
    /// This method handles deserialization and builds the ApiResponse wrapper.
    /// </summary>
    private async Task<ApiResponse<T>> SendAsync<T>(HttpRequestMessage request)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var response = await _httpClient.SendAsync(request);
            var responseBody = await response.Content.ReadAsStringAsync();
            stopwatch.Stop();

            // Extract diagnostics injected by the ObservabilityHandler
            var correlationId = response.Headers.TryGetValues("X-Kibo-Correlation-Id", out var corrValues)
                ? corrValues.FirstOrDefault() : null;
            var elapsedMs = response.Headers.TryGetValues("X-Kibo-Elapsed-Ms", out var elapsedValues)
                && long.TryParse(elapsedValues.FirstOrDefault(), out var ms) ? ms : stopwatch.ElapsedMilliseconds;
            var requestLog = response.Headers.TryGetValues("X-Kibo-Request-Log", out var reqValues)
                ? DecodeBase64(reqValues.FirstOrDefault()) : null;
            var responseLog = response.Headers.TryGetValues("X-Kibo-Response-Log", out var resValues)
                ? DecodeBase64(resValues.FirstOrDefault()) : null;

            // Attempt deserialization — gracefully handle non-JSON or error responses
            T? data = default;
            try
            {
                data = JsonSerializer.Deserialize<T>(responseBody, JsonOptions);
            }
            catch (JsonException)
            {
                // Deserialization failed (e.g., error response with different shape)
            }

            return new ApiResponse<T>
            {
                StatusCode = (int)response.StatusCode,
                Data = data,
                RawBody = responseBody,
                ElapsedMs = elapsedMs,
                RequestLog = requestLog,
                ResponseLog = responseLog,
                CorrelationId = correlationId
            };
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return new ApiResponse<T>
            {
                StatusCode = 0,
                Data = default,
                RawBody = $"Exception: {ex.GetType().Name} — {ex.Message}",
                ElapsedMs = stopwatch.ElapsedMilliseconds,
                RequestLog = null,
                ResponseLog = null,
                CorrelationId = null
            };
        }
    }

    private string BuildUrl(string path)
    {
        return _baseUrl.TrimEnd('/') + "/" + path.TrimStart('/');
    }

    private static string? DecodeBase64(string? encoded)
    {
        if (string.IsNullOrEmpty(encoded)) return null;
        try { return Encoding.UTF8.GetString(Convert.FromBase64String(encoded)); }
        catch { return null; }
    }

    /// <summary>Releases the HttpClient and its handler pipeline.</summary>
    public void Dispose()
    {
        _httpClient.Dispose();
    }
}
