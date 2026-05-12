using CronForge.Abstractions.Models;

namespace CronForge.Persistence.Abstractions;

public interface IExecutionStore
{
    Task SaveExecutionAsync(ExecutionRecord execution, CancellationToken ct = default);
    Task UpdateExecutionAsync(ExecutionRecord execution, CancellationToken ct = default);
    Task<ExecutionRecord?> GetExecutionAsync(string executionId, CancellationToken ct = default);
    Task<ExecutionRecord?> GetExecutionByKeyAsync(string executionKey, CancellationToken ct = default);
    Task<IReadOnlyList<ExecutionRecord>> GetRunningExecutionsForJobAsync(string jobId, CancellationToken ct = default);
    Task<int> CountRunningExecutionsForJobAsync(string jobId, CancellationToken ct = default);
    Task<IReadOnlyList<ExecutionRecord>> GetRecentExecutionsAsync(int take, CancellationToken ct = default);
    Task<long> GetNextFencingTokenAsync(string jobId, CancellationToken ct = default);
    Task<int> DeleteExecutionsCompletedBeforeAsync(DateTimeOffset cutoff, CancellationToken ct = default);
}
