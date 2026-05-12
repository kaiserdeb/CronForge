using System.Collections.Concurrent;
using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.InMemory;

public sealed class InMemoryQueueStore : IQueueStore
{
    private readonly ConcurrentDictionary<string, ConcurrentQueue<QueuedJob>> _queues = new();
    private readonly ConcurrentDictionary<string, ConcurrentQueue<QueuedJob>> _deadLetters = new();

    public Task EnqueueAsync(QueuedJob job, CancellationToken ct = default)
    {
        var queueKey = string.IsNullOrWhiteSpace(job.QueueName) ? job.JobId : job.QueueName;
        var queue = _queues.GetOrAdd(queueKey, _ => new ConcurrentQueue<QueuedJob>());
        queue.Enqueue(job);
        return Task.CompletedTask;
    }

    public Task<QueuedJob?> DequeueAsync(string queueName, CancellationToken ct = default)
    {
        if (_queues.TryGetValue(queueName, out var queue))
        {
            while (queue.TryDequeue(out var job))
            {
                if (job.DeadLetteredAt is not null)
                    continue;

                if (job.AvailableAt > DateTimeOffset.UtcNow)
                {
                    queue.Enqueue(job);
                    break;
                }

                return Task.FromResult<QueuedJob?>(job);
            }
        }

        return Task.FromResult<QueuedJob?>(null);
    }

    public Task<int> GetQueueLengthAsync(string queueName, CancellationToken ct = default)
    {
        if (_queues.TryGetValue(queueName, out var queue))
        {
            return Task.FromResult(queue.Count);
        }
        return Task.FromResult(0);
    }

    public Task MoveToDeadLetterAsync(QueuedJob job, string reason, CancellationToken ct = default)
    {
        var queueKey = string.IsNullOrWhiteSpace(job.QueueName) ? job.JobId : job.QueueName;
        var deadLetterQueue = _deadLetters.GetOrAdd(queueKey, _ => new ConcurrentQueue<QueuedJob>());
        deadLetterQueue.Enqueue(job with
        {
            DeadLetteredAt = DateTimeOffset.UtcNow,
            DeadLetterReason = reason
        });
        return Task.CompletedTask;
    }

    public Task<int> GetDeadLetterLengthAsync(string queueName, CancellationToken ct = default)
    {
        if (_deadLetters.TryGetValue(queueName, out var queue))
        {
            return Task.FromResult(queue.Count);
        }

        return Task.FromResult(0);
    }

    public Task<IReadOnlyList<QueuedJob>> GetDeadLettersAsync(string? queueName = null, int take = 100, CancellationToken ct = default)
    {
        if (take <= 0)
            return Task.FromResult<IReadOnlyList<QueuedJob>>(Array.Empty<QueuedJob>());

        IEnumerable<QueuedJob> items = string.IsNullOrWhiteSpace(queueName)
            ? _deadLetters.Values.SelectMany(queue => queue.ToArray())
            : _deadLetters.TryGetValue(queueName, out var queue)
                ? queue.ToArray()
                : Array.Empty<QueuedJob>();

        IReadOnlyList<QueuedJob> result = items
            .OrderByDescending(item => item.DeadLetteredAt ?? item.EnqueuedAt)
            .Take(take)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<bool> RequeueDeadLetterAsync(string queuedJobId, CancellationToken ct = default)
    {
        foreach (var pair in _deadLetters)
        {
            var retained = new List<QueuedJob>();
            QueuedJob? found = null;

            while (pair.Value.TryDequeue(out var item))
            {
                if (found is null && string.Equals(item.QueuedJobId, queuedJobId, StringComparison.Ordinal))
                {
                    found = item;
                    continue;
                }

                retained.Add(item);
            }

            foreach (var item in retained)
            {
                pair.Value.Enqueue(item);
            }

            if (found is null)
                continue;

            var queueKey = string.IsNullOrWhiteSpace(found.QueueName) ? found.JobId : found.QueueName;
            var queue = _queues.GetOrAdd(queueKey, _ => new ConcurrentQueue<QueuedJob>());
            queue.Enqueue(found with
            {
                AvailableAt = DateTimeOffset.UtcNow,
                AttemptCount = found.AttemptCount + 1,
                DeadLetteredAt = null,
                DeadLetterReason = null
            });
            return Task.FromResult(true);
        }

        return Task.FromResult(false);
    }
}
