using CronForge.Abstractions.Messaging;
using Microsoft.Extensions.Logging;

namespace CronForge.Core.Messaging;

public sealed class JobDispatcher : IJobDispatcher
{
    private readonly IJobMessageChannel _channel;
    private readonly ILogger<JobDispatcher> _logger;

    public JobDispatcher(IJobMessageChannel channel, ILogger<JobDispatcher> logger)
    {
        _channel = channel;
        _logger = logger;
    }

    public async Task<string> DispatchAsync(string jobId, Dictionary<string, object?>? data = null, string? idempotencyKey = null, CancellationToken ct = default)
    {
        var message = new JobMessage
        {
            JobId = jobId,
            IdempotencyKey = idempotencyKey,
            Data = data ?? new()
        };

        await _channel.PublishAsync(message, ct);
        _logger.LogInformation("Dispatched on-demand job {JobId}, message {MessageId}", jobId, message.MessageId);
        return message.MessageId;
    }

    public async Task<string> DispatchAsync(string jobTypeName, string? methodName, Dictionary<string, object?>? data = null, string? idempotencyKey = null, CancellationToken ct = default)
    {
        var message = new JobMessage
        {
            JobTypeName = jobTypeName,
            MethodName = methodName,
            IdempotencyKey = idempotencyKey,
            Data = data ?? new()
        };

        await _channel.PublishAsync(message, ct);
        _logger.LogInformation("Dispatched ad-hoc job {JobType}.{Method}, message {MessageId}",
            jobTypeName, methodName ?? "ExecuteAsync", message.MessageId);
        return message.MessageId;
    }
}
