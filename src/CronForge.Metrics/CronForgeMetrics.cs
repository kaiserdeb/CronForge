using System.Diagnostics.Metrics;
using CronForge.Abstractions.Models;
using CronForge.Abstractions.Scheduler;

namespace CronForge.Metrics;

public sealed class CronForgeMetrics : ICronForgeMetrics, IProcessMetricsSnapshotAccessor
{
    public static readonly string MeterName = "CronForge";

    private readonly Counter<long> _jobsCompleted;
    private readonly Counter<long> _jobsFailed;
    private readonly Counter<long> _jobsRetried;
    private readonly Histogram<double> _executionDuration;
    private readonly UpDownCounter<int> _jobsRunning;
    private double _cpuUsagePercent;
    private long _workingSetBytes;
    private long _privateMemoryBytes;
    private long _gcHeapBytes;
    private int _threadCount;
    private DateTimeOffset _lastProcessSampleAt;

    public CronForgeMetrics(IMeterFactory? meterFactory = null)
    {
        var meter = meterFactory?.Create(MeterName) ?? new Meter(MeterName);

        _jobsCompleted = meter.CreateCounter<long>(
            "cronforge.jobs.completed", "jobs", "Total completed job executions");

        _jobsFailed = meter.CreateCounter<long>(
            "cronforge.jobs.failed", "jobs", "Total failed job executions");

        _jobsRetried = meter.CreateCounter<long>(
            "cronforge.jobs.retried", "jobs", "Total job retry attempts");

        _executionDuration = meter.CreateHistogram<double>(
            "cronforge.jobs.duration", "ms", "Job execution duration in milliseconds");

        _jobsRunning = meter.CreateUpDownCounter<int>(
            "cronforge.jobs.running", "jobs", "Currently running jobs");

        meter.CreateObservableGauge(
            "cronforge.process.cpu.usage",
            () => _cpuUsagePercent,
            "%",
            "Current process CPU usage percentage");

        meter.CreateObservableGauge(
            "cronforge.process.memory.working_set",
            () => _workingSetBytes,
            "By",
            "Current process working set memory");

        meter.CreateObservableGauge(
            "cronforge.process.memory.private_bytes",
            () => _privateMemoryBytes,
            "By",
            "Current process private memory");

        meter.CreateObservableGauge(
            "cronforge.process.memory.gc_heap",
            () => _gcHeapBytes,
            "By",
            "Managed heap size");

        meter.CreateObservableGauge(
            "cronforge.process.threads",
            () => _threadCount,
            "threads",
            "Current process thread count");
    }

    public void JobStarted(string jobId)
    {
        _jobsRunning.Add(1, new KeyValuePair<string, object?>("job.id", jobId));
    }

    public void JobCompleted(string jobId, TimeSpan duration)
    {
        _jobsRunning.Add(-1, new KeyValuePair<string, object?>("job.id", jobId));
        _jobsCompleted.Add(1, new KeyValuePair<string, object?>("job.id", jobId));
        _executionDuration.Record(duration.TotalMilliseconds, new KeyValuePair<string, object?>("job.id", jobId));
    }

    public void JobFailed(string jobId, TimeSpan duration)
    {
        _jobsRunning.Add(-1, new KeyValuePair<string, object?>("job.id", jobId));
        _jobsFailed.Add(1, new KeyValuePair<string, object?>("job.id", jobId));
        _executionDuration.Record(duration.TotalMilliseconds, new KeyValuePair<string, object?>("job.id", jobId));
    }

    public void JobRetrying(string jobId, int attempt)
    {
        _jobsRetried.Add(1,
            new KeyValuePair<string, object?>("job.id", jobId),
            new KeyValuePair<string, object?>("retry.attempt", attempt));
    }

    public void QueueLengthUpdated(string queueName, int length)
    {
        // Observable gauges are typically polled; this is a push-based convenience
    }

    public void RecordActiveJobs(int count)
    {
        // Used for periodic reporting
    }

    public void RecordProcessSnapshot(ProcessMetricsSnapshot snapshot)
    {
        _cpuUsagePercent = snapshot.CpuUsagePercent;
        _workingSetBytes = snapshot.WorkingSetBytes;
        _privateMemoryBytes = snapshot.PrivateMemoryBytes;
        _gcHeapBytes = snapshot.GcHeapBytes;
        _threadCount = snapshot.ThreadCount;
        _lastProcessSampleAt = snapshot.SampledAt;
    }

    public Task<ProcessMetricsSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new ProcessMetricsSnapshot
        {
            CpuUsagePercent = _cpuUsagePercent,
            WorkingSetBytes = _workingSetBytes,
            PrivateMemoryBytes = _privateMemoryBytes,
            GcHeapBytes = _gcHeapBytes,
            ThreadCount = _threadCount,
            SampledAt = _lastProcessSampleAt == default ? DateTimeOffset.UtcNow : _lastProcessSampleAt
        });
    }
}
