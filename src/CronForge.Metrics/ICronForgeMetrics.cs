using CronForge.Abstractions.Models;

namespace CronForge.Metrics;

public interface ICronForgeMetrics
{
    void JobStarted(string jobId);
    void JobCompleted(string jobId, TimeSpan duration);
    void JobFailed(string jobId, TimeSpan duration);
    void JobRetrying(string jobId, int attempt);
    void QueueLengthUpdated(string queueName, int length);
    void RecordActiveJobs(int count);
    void RecordProcessSnapshot(ProcessMetricsSnapshot snapshot);
}
