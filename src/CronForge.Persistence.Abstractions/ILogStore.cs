using CronForge.Abstractions.Models;

namespace CronForge.Persistence.Abstractions;

public interface ILogStore
{
    Task AppendLogAsync(ExecutionLog log, CancellationToken ct = default);
    Task<IReadOnlyList<ExecutionLog>> GetLogsForExecutionAsync(string executionId, CancellationToken ct = default);
    Task<int> DeleteLogsOlderThanAsync(DateTimeOffset cutoff, CancellationToken ct = default);
}
