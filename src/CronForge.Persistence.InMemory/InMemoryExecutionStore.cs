using System.Collections.Concurrent;
using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.InMemory;

public sealed class InMemoryExecutionStore : IExecutionStore
{
    private readonly ConcurrentDictionary<string, ExecutionRecord> _executions = new();
    private readonly ConcurrentDictionary<string, long> _fencingTokens = new();

    public Task SaveExecutionAsync(ExecutionRecord execution, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(execution.ExecutionKey) &&
            _executions.Values.Any(e => e.ExecutionId != execution.ExecutionId && e.ExecutionKey == execution.ExecutionKey))
        {
            throw new InvalidOperationException($"Execution with key '{execution.ExecutionKey}' already exists.");
        }

        _executions[execution.ExecutionId] = execution;
        return Task.CompletedTask;
    }

    public Task UpdateExecutionAsync(ExecutionRecord execution, CancellationToken ct = default)
    {
        _executions[execution.ExecutionId] = execution;
        return Task.CompletedTask;
    }

    public Task<ExecutionRecord?> GetExecutionAsync(string executionId, CancellationToken ct = default)
    {
        _executions.TryGetValue(executionId, out var execution);
        return Task.FromResult(execution);
    }

    public Task<ExecutionRecord?> GetExecutionByKeyAsync(string executionKey, CancellationToken ct = default)
    {
        var execution = _executions.Values
            .OrderByDescending(e => e.ScheduledFireTime)
            .FirstOrDefault(e => e.ExecutionKey == executionKey);
        return Task.FromResult(execution);
    }

    public Task<IReadOnlyList<ExecutionRecord>> GetRunningExecutionsForJobAsync(string jobId, CancellationToken ct = default)
    {
        IReadOnlyList<ExecutionRecord> result = _executions.Values
            .Where(e => e.JobId == jobId && e.Status == ExecutionStatus.Running)
            .ToList();
        return Task.FromResult(result);
    }

    public Task<int> CountRunningExecutionsForJobAsync(string jobId, CancellationToken ct = default)
    {
        var count = _executions.Values
            .Count(e => e.JobId == jobId && e.Status == ExecutionStatus.Running);
        return Task.FromResult(count);
    }

    public Task<IReadOnlyList<ExecutionRecord>> GetRecentExecutionsAsync(int take, CancellationToken ct = default)
    {
        if (take <= 0)
            return Task.FromResult<IReadOnlyList<ExecutionRecord>>(Array.Empty<ExecutionRecord>());

        IReadOnlyList<ExecutionRecord> result = _executions.Values
            .OrderByDescending(e => e.StartedAt ?? e.ScheduledFireTime)
            .Take(take)
            .ToList();
        return Task.FromResult(result);
    }

    public Task<long> GetNextFencingTokenAsync(string jobId, CancellationToken ct = default)
    {
        var next = _fencingTokens.AddOrUpdate(jobId, 1, (_, current) => current + 1);
        return Task.FromResult(next);
    }

    public Task<int> DeleteExecutionsCompletedBeforeAsync(DateTimeOffset cutoff, CancellationToken ct = default)
    {
        var removed = 0;
        foreach (var pair in _executions.ToArray())
        {
            var completedAt = pair.Value.CompletedAt ?? pair.Value.ScheduledFireTime;
            if (completedAt >= cutoff)
                continue;

            if (_executions.TryRemove(pair.Key, out _))
                removed++;
        }

        return Task.FromResult(removed);
    }
}
