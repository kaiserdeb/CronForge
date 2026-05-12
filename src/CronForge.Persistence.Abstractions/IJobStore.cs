using CronForge.Abstractions.Models;

namespace CronForge.Persistence.Abstractions;

public interface IJobStore
{
    Task<JobDefinition?> GetJobAsync(string jobId, CancellationToken ct = default);
    Task<IReadOnlyList<JobDefinition>> GetAllJobsAsync(CancellationToken ct = default);
    Task SaveJobAsync(JobDefinition job, CancellationToken ct = default);
    Task DeleteJobAsync(string jobId, CancellationToken ct = default);
    Task<bool> JobExistsAsync(string jobId, CancellationToken ct = default);
}
