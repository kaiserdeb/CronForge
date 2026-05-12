using CronForge.Abstractions.Models;

namespace CronForge.Persistence.Abstractions;

public interface IQueueStore
{
    Task EnqueueAsync(QueuedJob job, CancellationToken ct = default);
    Task<QueuedJob?> DequeueAsync(string queueName, CancellationToken ct = default);
    Task<int> GetQueueLengthAsync(string queueName, CancellationToken ct = default);
    Task MoveToDeadLetterAsync(QueuedJob job, string reason, CancellationToken ct = default);
    Task<int> GetDeadLetterLengthAsync(string queueName, CancellationToken ct = default);
    Task<IReadOnlyList<QueuedJob>> GetDeadLettersAsync(string? queueName = null, int take = 100, CancellationToken ct = default);
    Task<bool> RequeueDeadLetterAsync(string queuedJobId, CancellationToken ct = default);
}
