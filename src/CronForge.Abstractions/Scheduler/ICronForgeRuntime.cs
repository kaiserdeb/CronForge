using CronForge.Abstractions.Models;

namespace CronForge.Abstractions.Scheduler;

public interface ICronForgeRuntime
{
    Task<CronForgeRuntimeSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default);
    Task DrainAsync(CancellationToken cancellationToken = default);
    Task ResumeAsync(CancellationToken cancellationToken = default);
    Task<bool> CancelExecutionAsync(string executionId, CancellationToken cancellationToken = default);
}
