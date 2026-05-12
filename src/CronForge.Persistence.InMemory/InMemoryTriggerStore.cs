using System.Collections.Concurrent;
using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.InMemory;

public sealed class InMemoryTriggerStore : ITriggerStore
{
    private readonly ConcurrentDictionary<string, TriggerDefinition> _triggers = new();

    public Task<TriggerDefinition?> GetTriggerAsync(string triggerId, CancellationToken ct = default)
    {
        _triggers.TryGetValue(triggerId, out var trigger);
        return Task.FromResult(trigger);
    }

    public Task<IReadOnlyList<TriggerDefinition>> GetTriggersForJobAsync(string jobId, CancellationToken ct = default)
    {
        IReadOnlyList<TriggerDefinition> result = _triggers.Values
            .Where(t => t.JobId == jobId)
            .ToList();
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<TriggerDefinition>> GetFireableTriggersAsync(DateTimeOffset ceiling, CancellationToken ct = default)
    {
        IReadOnlyList<TriggerDefinition> result = _triggers.Values
            .Where(t => t.State == TriggerState.Active
                && t.NextFireTime.HasValue
                && t.NextFireTime.Value <= ceiling)
            .ToList();
        return Task.FromResult(result);
    }

    public Task SaveTriggerAsync(TriggerDefinition trigger, CancellationToken ct = default)
    {
        _triggers[trigger.TriggerId] = trigger;
        return Task.CompletedTask;
    }

    public Task DeleteTriggersForJobAsync(string jobId, CancellationToken ct = default)
    {
        var toRemove = _triggers.Values.Where(t => t.JobId == jobId).Select(t => t.TriggerId).ToList();
        foreach (var id in toRemove)
        {
            _triggers.TryRemove(id, out _);
        }
        return Task.CompletedTask;
    }

    public Task UpdateTriggerStateAsync(string triggerId, TriggerState state, CancellationToken ct = default)
    {
        if (_triggers.TryGetValue(triggerId, out var trigger))
        {
            trigger.State = state;
        }
        return Task.CompletedTask;
    }
}
