namespace CronForge.Abstractions.Messaging;

public interface IJobMessageChannel
{
    ValueTask PublishAsync(JobMessage message, CancellationToken ct = default);
    IAsyncEnumerable<JobMessage> ConsumeAsync(CancellationToken ct = default);
    ValueTask CompleteAsync(JobMessage message, CancellationToken ct = default);
    ValueTask AbandonAsync(JobMessage message, string? reason = null, CancellationToken ct = default);
}
