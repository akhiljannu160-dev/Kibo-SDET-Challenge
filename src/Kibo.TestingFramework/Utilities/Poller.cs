namespace Kibo.TestingFramework.Utilities;

/// <summary>
/// Generic async polling utility that replaces Thread.Sleep() with smart condition-based waiting.
/// 
/// Benefits over Thread.Sleep:
/// - Returns immediately when the condition is met (no wasted time)
/// - Configurable timeout prevents infinite waits
/// - Provides clear diagnostics on timeout (last observed state + elapsed time)
/// - Generic: works with any async operation, not just orders
/// - Supports cancellation tokens for graceful test teardown
/// 
/// Usage:
///   var result = await Poller.WaitUntilAsync(
///       action: () => client.GetAsync&lt;Order&gt;($"/v1/orders/{id}"),
///       condition: r => r.Data?.Status == "ReadyForFulfillment",
///       interval: TimeSpan.FromMilliseconds(500),
///       timeout: TimeSpan.FromSeconds(15)
///   );
/// </summary>
public static class Poller
{
    /// <summary>
    /// Repeatedly invokes an async action until a condition is satisfied or timeout is reached.
    /// </summary>
    /// <typeparam name="T">The type returned by the polling action.</typeparam>
    /// <param name="action">Async function to invoke on each poll cycle.</param>
    /// <param name="condition">Predicate that determines success. Polling stops when this returns true.</param>
    /// <param name="interval">Delay between poll attempts. Default: 500ms.</param>
    /// <param name="timeout">Maximum total time to poll before throwing. Default: 15s.</param>
    /// <param name="cancellationToken">Optional cancellation token for cooperative cancellation.</param>
    /// <returns>The first result where the condition is satisfied.</returns>
    /// <exception cref="TimeoutException">Thrown when the timeout elapses without the condition being met.</exception>
    public static async Task<T> WaitUntilAsync<T>(
        Func<Task<T>> action,
        Func<T, bool> condition,
        TimeSpan? interval = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        var pollInterval = interval ?? TimeSpan.FromMilliseconds(500);
        var pollTimeout = timeout ?? TimeSpan.FromSeconds(15);

        var startTime = DateTime.UtcNow;
        T? lastResult = default;
        Exception? lastException = null;
        int attempts = 0;

        while (DateTime.UtcNow - startTime < pollTimeout)
        {
            cancellationToken.ThrowIfCancellationRequested();
            attempts++;

            try
            {
                lastResult = await action();

                if (condition(lastResult))
                    return lastResult;
            }
            catch (Exception ex)
            {
                lastException = ex;
            }

            await Task.Delay(pollInterval, cancellationToken);
        }

        // Build a descriptive timeout message for easy CI/CD debugging
        var elapsed = DateTime.UtcNow - startTime;
        var message = $"Polling timed out after {elapsed.TotalSeconds:F1}s ({attempts} attempts). " +
                      $"Last observed state: {lastResult?.ToString() ?? "<null>"}";

        if (lastException != null)
            message += $" | Last exception: {lastException.GetType().Name}: {lastException.Message}";

        throw new TimeoutException(message);
    }
}
