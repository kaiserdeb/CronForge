using CronForge.Abstractions.Models;

namespace CronForge.Persistence.Abstractions;

public interface ITriggerStore
{
    Task<TriggerDefinition?> GetTriggerAsync(string triggerId, CancellationToken ct = default);
    Task<IReadOnlyList<TriggerDefinition>> GetTriggersForJobAsync(string jobId, CancellationToken ct = default);
    Task<IReadOnlyList<TriggerDefinition>> GetFireableTriggersAsync(DateTimeOffset ceiling, CancellationToken ct = default);
    Task SaveTriggerAsync(TriggerDefinition trigger, CancellationToken ct = default);
    Task DeleteTriggersForJobAsync(string jobId, CancellationToken ct = default);
    Task UpdateTriggerStateAsync(string triggerId, TriggerState state, CancellationToken ct = default);
}
