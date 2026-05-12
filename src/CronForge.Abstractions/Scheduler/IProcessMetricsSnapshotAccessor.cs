using CronForge.Abstractions.Models;

namespace CronForge.Abstractions.Scheduler;

public interface IProcessMetricsSnapshotAccessor
{
    Task<ProcessMetricsSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default);
}
