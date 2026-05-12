namespace CronForge.Abstractions.Messaging;

public interface IJobDispatcher
{
    /// <summary>
    /// Dispatches a registered job by its ID for immediate execution.
    /// </summary>
    Task<string> DispatchAsync(string jobId, Dictionary<string, object?>? data = null, string? idempotencyKey = null, CancellationToken ct = default);

    /// <summary>
    /// Dispatches an ad-hoc job by type name for immediate one-time execution.
    /// </summary>
    Task<string> DispatchAsync(string jobTypeName, string? methodName, Dictionary<string, object?>? data = null, string? idempotencyKey = null, CancellationToken ct = default);
}
