using System.Collections.Concurrent;
using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.InMemory;

public sealed class InMemoryJobStore : IJobStore
{
    private readonly ConcurrentDictionary<string, JobDefinition> _jobs = new();

    public Task<JobDefinition?> GetJobAsync(string jobId, CancellationToken ct = default)
    {
        _jobs.TryGetValue(jobId, out var job);
        return Task.FromResult(job);
    }

    public Task<IReadOnlyList<JobDefinition>> GetAllJobsAsync(CancellationToken ct = default)
    {
        IReadOnlyList<JobDefinition> result = _jobs.Values.ToList();
        return Task.FromResult(result);
    }

    public Task SaveJobAsync(JobDefinition job, CancellationToken ct = default)
    {
        _jobs[job.JobId] = job;
        return Task.CompletedTask;
    }

    public Task DeleteJobAsync(string jobId, CancellationToken ct = default)
    {
        _jobs.TryRemove(jobId, out _);
        return Task.CompletedTask;
    }

    public Task<bool> JobExistsAsync(string jobId, CancellationToken ct = default)
    {
        return Task.FromResult(_jobs.ContainsKey(jobId));
    }
}
