using System.Collections.Concurrent;
using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.InMemory;

public sealed class InMemoryLogStore : ILogStore
{
    private readonly ConcurrentDictionary<string, List<ExecutionLog>> _logs = new();
    private readonly object _lock = new();

    public Task AppendLogAsync(ExecutionLog log, CancellationToken ct = default)
    {
        var list = _logs.GetOrAdd(log.ExecutionId, _ => new List<ExecutionLog>());
        lock (_lock)
        {
            list.Add(log);
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ExecutionLog>> GetLogsForExecutionAsync(string executionId, CancellationToken ct = default)
    {
        if (_logs.TryGetValue(executionId, out var list))
        {
            lock (_lock)
            {
                IReadOnlyList<ExecutionLog> result = list.ToList();
                return Task.FromResult(result);
            }
        }
        IReadOnlyList<ExecutionLog> empty = Array.Empty<ExecutionLog>();
        return Task.FromResult(empty);
    }

    public Task<int> DeleteLogsOlderThanAsync(DateTimeOffset cutoff, CancellationToken ct = default)
    {
        var removed = 0;
        foreach (var pair in _logs.ToArray())
        {
            lock (_lock)
            {
                removed += pair.Value.RemoveAll(log => log.Timestamp < cutoff);
                if (pair.Value.Count == 0)
                    _logs.TryRemove(pair.Key, out _);
            }
        }

        return Task.FromResult(removed);
    }
}
