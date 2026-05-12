using System.Collections.Concurrent;
using CronForge.Abstractions.Configuration;
using CronForge.Abstractions.Messaging;
using CronForge.Abstractions.Models;
using CronForge.Abstractions.Scheduler;
using CronForge.Core.Configuration;
using CronForge.DistributedLock.Abstractions;
using CronForge.Execution.Executor;
using CronForge.Persistence.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CronForge.Core.Scheduling;

public sealed class SchedulerEngine : IScheduler, ICronForgeRuntime
{
    private readonly IJobStore _jobStore;
    private readonly ITriggerStore _triggerStore;
    private readonly IExecutionStore _executionStore;
    private readonly IQueueStore _queueStore;
    private readonly IDistributedLockProvider _lockProvider;
    private readonly JobExecutor _jobExecutor;
    private readonly TriggerEvaluator _triggerEvaluator;
    private readonly IJobDispatcher _jobDispatcher;
    private readonly IProcessMetricsSnapshotAccessor _processMetrics;
    private readonly CronForgeOptions _options;
    private readonly ILogger<SchedulerEngine> _logger;

    private readonly ConcurrentDictionary<string, Task> _runningTasks = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _executionCancellationSources = new();
    private readonly SemaphoreSlim _concurrencySemaphore;
    private CancellationTokenSource? _cts;
    private const int MisfireGraceSeconds = 5;
    private volatile bool _isStarted;
    private volatile bool _isDraining;
    private DateTimeOffset? _lastSchedulerPollAt;
    private DateTimeOffset? _lastQueueSweepAt;

    public SchedulerEngine(
        IJobStore jobStore,
        ITriggerStore triggerStore,
        IExecutionStore executionStore,
        IQueueStore queueStore,
        IDistributedLockProvider lockProvider,
        JobExecutor jobExecutor,
        TriggerEvaluator triggerEvaluator,
        IJobDispatcher jobDispatcher,
        IProcessMetricsSnapshotAccessor processMetrics,
        IOptions<CronForgeOptions> options,
        ILogger<SchedulerEngine> logger)
    {
        _jobStore = jobStore;
        _triggerStore = triggerStore;
        _executionStore = executionStore;
        _queueStore = queueStore;
        _lockProvider = lockProvider;
        _jobExecutor = jobExecutor;
        _triggerEvaluator = triggerEvaluator;
        _jobDispatcher = jobDispatcher;
        _processMetrics = processMetrics;
        _options = options.Value;
        _logger = logger;
        _concurrencySemaphore = new SemaphoreSlim(_options.MaxConcurrentJobs, _options.MaxConcurrentJobs);
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _isStarted = true;
        _logger.LogInformation("CronForge scheduler starting on node {NodeId}", _options.NodeId);

        while (!_cts.Token.IsCancellationRequested)
        {
            try
            {
                if (_isDraining)
                {
                    _logger.LogDebug("CronForge scheduler is in drain mode on node {NodeId}", _options.NodeId);
                }
                else
                {
                    await PollAndExecuteAsync(_cts.Token);
                    await ProcessQueuesAsync(_cts.Token);
                }
            }
            catch (OperationCanceledException) when (_cts.Token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in scheduler loop");
            }

            try
            {
                await Task.Delay(_options.PollingInterval, _cts.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("CronForge scheduler stopping on node {NodeId}", _options.NodeId);
        _isStarted = false;
        _cts?.Cancel();

        // Wait for running tasks to complete
        var runningTasks = _runningTasks.Values.ToArray();
        if (runningTasks.Length > 0)
        {
            _logger.LogInformation("Waiting for {Count} running jobs to complete", runningTasks.Length);
            using var timeoutCts = new CancellationTokenSource(_options.ShutdownTimeout);
            try
            {
                await Task.WhenAll(runningTasks).WaitAsync(timeoutCts.Token);
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("Shutdown timeout reached, {Count} jobs still running", _runningTasks.Count);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error during shutdown");
            }
        }
    }

    private async Task PollAndExecuteAsync(CancellationToken ct)
    {
        _lastSchedulerPollAt = DateTimeOffset.UtcNow;
        var now = DateTimeOffset.UtcNow;
        var triggers = await _triggerStore.GetFireableTriggersAsync(now, ct);

        foreach (var trigger in triggers)
        {
            if (ct.IsCancellationRequested) break;

            var @lock = await _lockProvider.TryAcquireAsync($"trigger:{trigger.TriggerId}", _options.LockDuration, ct);
            if (@lock is null) continue;

            try
            {
                var job = await _jobStore.GetJobAsync(trigger.JobId, ct);
                if (job is null || !job.Enabled)
                {
                    await @lock.ReleaseAsync(ct);
                    continue;
                }

                var scheduledFireTime = trigger.NextFireTime!.Value;
                var isMisfire = scheduledFireTime < now.AddSeconds(-MisfireGraceSeconds);
                if (isMisfire)
                {
                    var action = HandleMisfire(trigger, scheduledFireTime, now);
                    if (action == MisfireHandlingResult.Skip)
                    {
                        await _triggerStore.SaveTriggerAsync(trigger, ct);
                        await @lock.ReleaseAsync(ct);
                        continue;
                    }
                }

                // Check concurrency
                if (!job.AllowConcurrent)
                {
                    var jobLock = await _lockProvider.TryAcquireAsync($"job:{job.JobId}:nonconcurrent", _options.LockDuration, ct);
                    if (jobLock is null)
                    {
                        await EnqueueNonConcurrentExecutionAsync(job, trigger.TriggerId, scheduledFireTime, ct);
                        _logger.LogInformation("Job {JobId} queued (concurrent execution not allowed)", job.JobId);
                        UpdateTriggerNextFireTime(
                            trigger,
                            isMisfire && trigger.MisfirePolicy == MisfirePolicy.CatchUp ? scheduledFireTime : now);
                        await _triggerStore.SaveTriggerAsync(trigger, ct);
                        await @lock.ReleaseAsync(ct);
                        continue;
                    }

                    // Update trigger before dispatching
                    UpdateTriggerNextFireTime(
                        trigger,
                        isMisfire && trigger.MisfirePolicy == MisfirePolicy.CatchUp ? scheduledFireTime : now);
                    await _triggerStore.SaveTriggerAsync(trigger, ct);

                    var execution = await CreateExecutionAsync(job.JobId, trigger.TriggerId, scheduledFireTime, ct);
                    if (execution is null)
                    {
                        await jobLock.ReleaseAsync(ct);
                        await @lock.ReleaseAsync(ct);
                        continue;
                    }

                    // Fire and track (holding both trigger lock and job-level non-concurrent lock)
                    DispatchExecution(job, trigger, execution, ct, @lock, jobLock);
                    continue;
                }

                // Update trigger before dispatching
                UpdateTriggerNextFireTime(
                    trigger,
                    isMisfire && trigger.MisfirePolicy == MisfirePolicy.CatchUp ? scheduledFireTime : now);
                await _triggerStore.SaveTriggerAsync(trigger, ct);

                var concurrentExecution = await CreateExecutionAsync(job.JobId, trigger.TriggerId, scheduledFireTime, ct);
                if (concurrentExecution is null)
                {
                    await @lock.ReleaseAsync(ct);
                    continue;
                }

                // Fire and track
                DispatchExecution(job, trigger, concurrentExecution, ct, @lock);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing trigger {TriggerId}", trigger.TriggerId);
                await @lock.ReleaseAsync(ct);
            }
        }
    }

    private async Task ProcessQueuesAsync(CancellationToken ct)
    {
        _lastQueueSweepAt = DateTimeOffset.UtcNow;
        var jobs = await _jobStore.GetAllJobsAsync(ct);
        var queuedJobs = jobs.Where(j => !j.AllowConcurrent && j.Enabled).ToList();

        foreach (var job in queuedJobs)
        {
            if (ct.IsCancellationRequested) break;

            var jobLock = await _lockProvider.TryAcquireAsync($"job:{job.JobId}:nonconcurrent", _options.LockDuration, ct);
            if (jobLock is null) continue;

            var queueName = job.QueueName ?? job.JobId;
            var queued = await _queueStore.DequeueAsync(queueName, ct);
            if (queued is null)
            {
                await jobLock.ReleaseAsync(ct);
                continue;
            }

            var trigger = await _triggerStore.GetTriggerAsync(queued.TriggerId, ct);
            if (trigger is null)
            {
                await _queueStore.MoveToDeadLetterAsync(queued, $"Trigger '{queued.TriggerId}' not found.", ct);
                await jobLock.ReleaseAsync(ct);
                continue;
            }

            var execution = await CreateExecutionAsync(job.JobId, trigger.TriggerId, queued.ScheduledFireTime, ct);
            if (execution is null)
            {
                await jobLock.ReleaseAsync(ct);
                continue;
            }

            DispatchExecution(job, trigger, execution, ct, jobLock);
        }
    }

    private void DispatchExecution(
        JobDefinition job,
        TriggerDefinition trigger,
        ExecutionRecord execution,
        CancellationToken ct,
        params IDistributedLock?[] locksToRelease)
    {
        var locks = locksToRelease.Where(l => l is not null).Cast<IDistributedLock>().ToArray();
        var executionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _executionCancellationSources[execution.ExecutionId] = executionCts;
        var task = Task.Run(() => RunExecutionAsync(job, trigger, execution, locks, executionCts));
        _runningTasks.TryAdd(execution.ExecutionId, task);
    }

    private async Task RunExecutionAsync(
        JobDefinition job,
        TriggerDefinition trigger,
        ExecutionRecord execution,
        IReadOnlyList<IDistributedLock> locksToRelease,
        CancellationTokenSource executionCts)
    {
        var ct = executionCts.Token;
        using var renewalCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var renewalTask = StartLockRenewalAsync(locksToRelease, execution.ExecutionId, renewalCts.Token);

        try
        {
            await _concurrencySemaphore.WaitAsync(ct);
            try
            {
                await _jobExecutor.ExecuteAsync(job, trigger, execution, ct);
            }
            finally
            {
                _concurrencySemaphore.Release();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _logger.LogDebug("Execution {ExecutionId} canceled before completion", execution.ExecutionId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error while running execution {ExecutionId}", execution.ExecutionId);
        }
        finally
        {
            renewalCts.Cancel();
            try
            {
                await renewalTask;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested || renewalCts.IsCancellationRequested)
            {
            }

            foreach (var @lock in locksToRelease)
            {
                try
                {
                    await @lock.ReleaseAsync();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to release lock for execution {ExecutionId}", execution.ExecutionId);
                }
            }
            _executionCancellationSources.TryRemove(execution.ExecutionId, out _);
            executionCts.Dispose();
            _runningTasks.TryRemove(execution.ExecutionId, out _);
        }
    }

    private async Task EnqueueNonConcurrentExecutionAsync(
        JobDefinition job,
        string triggerId,
        DateTimeOffset scheduledFireTime,
        CancellationToken ct)
    {
        var queueName = job.QueueName ?? job.JobId;
        await _queueStore.EnqueueAsync(new QueuedJob
        {
            QueuedJobId = Guid.NewGuid().ToString("N"),
            JobId = job.JobId,
            TriggerId = triggerId,
            QueueName = queueName,
            ScheduledFireTime = scheduledFireTime,
            AvailableAt = DateTimeOffset.UtcNow
        }, ct);
    }

    private async Task<ExecutionRecord?> CreateExecutionAsync(
        string jobId,
        string triggerId,
        DateTimeOffset scheduledFireTime,
        CancellationToken ct)
    {
        var executionKey = BuildExecutionKey(jobId, triggerId, scheduledFireTime);
        var existing = await _executionStore.GetExecutionByKeyAsync(executionKey, ct);
        if (existing is not null)
        {
            _logger.LogDebug(
                "Skipping duplicate execution creation for job {JobId}, trigger {TriggerId}, key {ExecutionKey}",
                jobId,
                triggerId,
                executionKey);
            return null;
        }

        var fencingToken = await _executionStore.GetNextFencingTokenAsync(jobId, ct);
        var execution = new ExecutionRecord
        {
            ExecutionId = Guid.NewGuid().ToString("N"),
            JobId = jobId,
            TriggerId = triggerId,
            ExecutionKey = executionKey,
            FencingToken = fencingToken,
            Status = ExecutionStatus.Queued,
            ScheduledFireTime = scheduledFireTime,
            NodeId = _options.NodeId
        };
        try
        {
            await _executionStore.SaveExecutionAsync(execution, ct);
        }
        catch (Exception)
        {
            var persisted = await _executionStore.GetExecutionByKeyAsync(executionKey, ct);
            if (persisted is not null)
            {
                _logger.LogDebug(
                    "Detected duplicate execution creation race for job {JobId}, trigger {TriggerId}, key {ExecutionKey}",
                    jobId,
                    triggerId,
                    executionKey);
                return null;
            }

            throw;
        }

        return execution;
    }

    private static string BuildExecutionKey(string jobId, string triggerId, DateTimeOffset scheduledFireTime) =>
        $"{jobId}|{triggerId}|{scheduledFireTime.UtcDateTime:O}";

    private async Task StartLockRenewalAsync(
        IReadOnlyList<IDistributedLock> locksToRenew,
        string executionId,
        CancellationToken ct)
    {
        if (locksToRenew.Count == 0)
            return;

        var renewalInterval = _options.LockRenewalInterval <= TimeSpan.Zero
            ? TimeSpan.FromSeconds(30)
            : _options.LockRenewalInterval;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(renewalInterval, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }

            foreach (var @lock in locksToRenew)
            {
                try
                {
                    var renewed = await @lock.RenewAsync(_options.LockDuration, ct);
                    if (!renewed)
                    {
                        _logger.LogWarning(
                            "Failed to renew lock {Resource} for execution {ExecutionId}",
                            @lock.Resource,
                            executionId);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Error renewing lock {Resource} for execution {ExecutionId}",
                        @lock.Resource,
                        executionId);
                }
            }
        }
    }

    private MisfireHandlingResult HandleMisfire(TriggerDefinition trigger, DateTimeOffset scheduledFireTime, DateTimeOffset now)
    {
        switch (trigger.MisfirePolicy)
        {
            case MisfirePolicy.Skip:
                _logger.LogInformation(
                    "Skipping misfired trigger {TriggerId} for job {JobId} scheduled at {ScheduledFireTime}",
                    trigger.TriggerId,
                    trigger.JobId,
                    scheduledFireTime);
                UpdateTriggerNextFireTime(trigger, now);
                return MisfireHandlingResult.Skip;

            case MisfirePolicy.CatchUp:
                _logger.LogWarning(
                    "Catch-up execution for trigger {TriggerId} of job {JobId} scheduled at {ScheduledFireTime}",
                    trigger.TriggerId,
                    trigger.JobId,
                    scheduledFireTime);
                return MisfireHandlingResult.Execute;

            case MisfirePolicy.FireNow:
            default:
                _logger.LogWarning(
                    "Fire-now misfire policy for trigger {TriggerId} of job {JobId} scheduled at {ScheduledFireTime}",
                    trigger.TriggerId,
                    trigger.JobId,
                    scheduledFireTime);
                return MisfireHandlingResult.Execute;
        }
    }

    private void UpdateTriggerNextFireTime(TriggerDefinition trigger, DateTimeOffset referenceTime)
    {
        trigger.LastFireTime = trigger.NextFireTime;
        var next = _triggerEvaluator.ComputeNextFireTime(trigger, referenceTime);
        trigger.NextFireTime = next;

        if (next is null)
        {
            trigger.State = TriggerState.Complete;
        }
    }

    private enum MisfireHandlingResult
    {
        Execute,
        Skip
    }

    public async Task<string> ScheduleJobAsync(Action<IJobConfigurator> configure, CancellationToken cancellationToken = default)
    {
        var configurator = new JobConfigurator();
        configure(configurator);

        var (jobDefinition, triggers) = configurator.Build();

        // Compute initial NextFireTime for each trigger
        foreach (var trigger in triggers)
        {
            var next = _triggerEvaluator.ComputeNextFireTime(trigger, DateTimeOffset.UtcNow);
            trigger.NextFireTime = next;
            if (next is null)
            {
                trigger.State = TriggerState.Complete;
            }
        }

        await _jobStore.SaveJobAsync(jobDefinition, cancellationToken);

        foreach (var trigger in triggers)
        {
            await _triggerStore.SaveTriggerAsync(trigger, cancellationToken);
        }

        _logger.LogInformation("Job {JobId} scheduled with {TriggerCount} trigger(s)", jobDefinition.JobId, triggers.Count);
        return jobDefinition.JobId;
    }

    public async Task PauseJobAsync(string jobId, CancellationToken cancellationToken = default)
    {
        var triggers = await _triggerStore.GetTriggersForJobAsync(jobId, cancellationToken);
        foreach (var trigger in triggers)
        {
            await _triggerStore.UpdateTriggerStateAsync(trigger.TriggerId, TriggerState.Paused, cancellationToken);
        }
        _logger.LogInformation("Job {JobId} paused", jobId);
    }

    public async Task ResumeJobAsync(string jobId, CancellationToken cancellationToken = default)
    {
        var triggers = await _triggerStore.GetTriggersForJobAsync(jobId, cancellationToken);
        foreach (var trigger in triggers)
        {
            await _triggerStore.UpdateTriggerStateAsync(trigger.TriggerId, TriggerState.Active, cancellationToken);
        }
        _logger.LogInformation("Job {JobId} resumed", jobId);
    }

    public async Task TriggerJobAsync(string jobId, CancellationToken cancellationToken = default)
    {
        var job = await _jobStore.GetJobAsync(jobId, cancellationToken);
        if (job is null)
            throw new InvalidOperationException($"Job '{jobId}' not found");

        var triggers = await _triggerStore.GetTriggersForJobAsync(jobId, cancellationToken);
        var trigger = triggers.FirstOrDefault()
            ?? throw new InvalidOperationException($"No triggers found for job '{jobId}'");

        if (!job.AllowConcurrent)
        {
            var jobLock = await _lockProvider.TryAcquireAsync($"job:{job.JobId}:nonconcurrent", _options.LockDuration, cancellationToken);
            if (jobLock is null)
            {
                await EnqueueNonConcurrentExecutionAsync(job, trigger.TriggerId, DateTimeOffset.UtcNow, cancellationToken);
                _logger.LogInformation("Manual trigger for job {JobId} queued (concurrent execution not allowed)", jobId);
                return;
            }

            var execution = await CreateExecutionAsync(job.JobId, trigger.TriggerId, DateTimeOffset.UtcNow, cancellationToken);
            if (execution is null)
            {
                await jobLock.ReleaseAsync(cancellationToken);
                return;
            }
            DispatchExecution(job, trigger, execution, cancellationToken, jobLock);
            _logger.LogInformation("Job {JobId} triggered manually", jobId);
            return;
        }

        var concurrentExecution = await CreateExecutionAsync(job.JobId, trigger.TriggerId, DateTimeOffset.UtcNow, cancellationToken);
        if (concurrentExecution is null)
            return;
        DispatchExecution(job, trigger, concurrentExecution, cancellationToken);

        _logger.LogInformation("Job {JobId} triggered manually", jobId);
    }

    public async Task DeleteJobAsync(string jobId, CancellationToken cancellationToken = default)
    {
        await _triggerStore.DeleteTriggersForJobAsync(jobId, cancellationToken);
        await _jobStore.DeleteJobAsync(jobId, cancellationToken);
        _logger.LogInformation("Job {JobId} deleted", jobId);
    }

    public async Task<string> ExecuteOnceAsync(Action<IJobConfigurator> configure, CancellationToken cancellationToken = default)
    {
        var configurator = new JobConfigurator();
        configure(configurator);
        var (jobDefinition, _) = configurator.BuildWithoutTriggerValidation();

        // Dispatch via message channel for immediate execution
        var messageId = await _jobDispatcher.DispatchAsync(
            jobDefinition.JobTypeAssemblyQualifiedName,
            jobDefinition.MethodName,
            jobDefinition.JobData,
            null,
            cancellationToken);

        _logger.LogInformation("One-time execution dispatched for job type {JobType}, message {MessageId}",
            jobDefinition.JobTypeAssemblyQualifiedName, messageId);
        return messageId;
    }

    public async Task<CronForgeRuntimeSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default)
    {
        var processSnapshot = await _processMetrics.GetSnapshotAsync(cancellationToken);
        return new CronForgeRuntimeSnapshot
        {
            NodeId = _options.NodeId,
            IsStarted = _isStarted,
            IsDraining = _isDraining,
            RunningExecutionCount = _runningTasks.Count,
            LastSchedulerPollAt = _lastSchedulerPollAt,
            LastQueueSweepAt = _lastQueueSweepAt,
            Process = processSnapshot,
            Timestamp = DateTimeOffset.UtcNow
        };
    }

    public Task DrainAsync(CancellationToken cancellationToken = default)
    {
        _isDraining = true;
        _logger.LogInformation("CronForge scheduler entered drain mode on node {NodeId}", _options.NodeId);
        return Task.CompletedTask;
    }

    public Task ResumeAsync(CancellationToken cancellationToken = default)
    {
        _isDraining = false;
        _logger.LogInformation("CronForge scheduler resumed from drain mode on node {NodeId}", _options.NodeId);
        return Task.CompletedTask;
    }

    public Task<bool> CancelExecutionAsync(string executionId, CancellationToken cancellationToken = default)
    {
        if (_executionCancellationSources.TryGetValue(executionId, out var cancellationSource))
        {
            cancellationSource.Cancel();
            _logger.LogInformation("Cancellation requested for execution {ExecutionId}", executionId);
            return Task.FromResult(true);
        }

        return Task.FromResult(false);
    }
}
