using CronForge.Abstractions.Jobs;
using CronForge.Abstractions.Models;
using CronForge.Execution.Activation;
using CronForge.Execution.Context;
using CronForge.Execution.Pipeline;
using CronForge.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace CronForge.Execution.Executor;

public sealed class JobExecutor
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IJobActivator _jobActivator;
    private readonly MiddlewarePipeline _pipeline;
    private readonly IExecutionStore _executionStore;
    private readonly ILogStore _logStore;
    private readonly ILogger<JobExecutor> _logger;
    private readonly IJobTypeResolver? _jobTypeResolver;

    public JobExecutor(
        IServiceProvider serviceProvider,
        IJobActivator jobActivator,
        MiddlewarePipeline pipeline,
        IExecutionStore executionStore,
        ILogStore logStore,
        ILogger<JobExecutor> logger,
        IJobTypeResolver? jobTypeResolver = null)
    {
        _serviceProvider = serviceProvider;
        _jobActivator = jobActivator;
        _pipeline = pipeline;
        _executionStore = executionStore;
        _logStore = logStore;
        _logger = logger;
        _jobTypeResolver = jobTypeResolver;
    }

    public async Task ExecuteAsync(
        JobDefinition jobDefinition,
        TriggerDefinition trigger,
        ExecutionRecord execution,
        CancellationToken cancellationToken)
    {
        using var scope = _serviceProvider.CreateScope();

        // Resolve job type: try standard resolution first, then plugin resolver
        var jobType = Type.GetType(jobDefinition.JobTypeAssemblyQualifiedName)
            ?? _jobTypeResolver?.ResolveType(jobDefinition.JobTypeAssemblyQualifiedName);

        if (jobType is null)
        {
            execution.Status = ExecutionStatus.Failed;
            execution.ErrorMessage = $"Job type '{jobDefinition.JobTypeAssemblyQualifiedName}' not found";
            execution.CompletedAt = DateTimeOffset.UtcNow;
            await _executionStore.UpdateExecutionAsync(execution, cancellationToken);
            _logger.LogError("Job type not found: {TypeName}", jobDefinition.JobTypeAssemblyQualifiedName);
            return;
        }

        var jobInstance = _jobActivator.ActivateJob(scope.ServiceProvider, jobType);
        var context = new JobExecutionContext(execution, jobDefinition, trigger, _logStore, cancellationToken);

        execution.Status = ExecutionStatus.Running;
        execution.StartedAt = DateTimeOffset.UtcNow;
        CaptureExecutionMemoryStart(execution);
        await _executionStore.UpdateExecutionAsync(execution, cancellationToken);

        try
        {
            IJob effectiveJob;

            if (!string.IsNullOrEmpty(jobDefinition.MethodName))
            {
                // Dynamic method invocation — wrap in DynamicMethodJob
                var method = DynamicMethodJob.ResolveMethod(jobType, jobDefinition.MethodName);
                effectiveJob = new DynamicMethodJob(jobInstance, method);
                _logger.LogDebug("Executing job {JobId} via method {MethodName}",
                    jobDefinition.JobId, jobDefinition.MethodName);
            }
            else
            {
                // Standard execution via ExecuteAsync
                effectiveJob = jobInstance;
            }

            await _pipeline.ExecuteAsync(context, effectiveJob, cancellationToken);

            if (execution.Status == ExecutionStatus.Running)
            {
                execution.Status = ExecutionStatus.Completed;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            execution.Status = ExecutionStatus.Cancelled;
            _logger.LogWarning("Job {JobId} execution {ExecutionId} was cancelled",
                jobDefinition.JobId, execution.ExecutionId);
        }
        catch (TimeoutException)
        {
            execution.Status = ExecutionStatus.TimedOut;
        }
        catch (Exception ex)
        {
            execution.Status = ExecutionStatus.Failed;
            execution.ErrorMessage = ex.Message;
            execution.ErrorStackTrace = ex.StackTrace;
            _logger.LogError(ex, "Job {JobId} execution {ExecutionId} failed",
                jobDefinition.JobId, execution.ExecutionId);
        }
        finally
        {
            execution.CompletedAt = DateTimeOffset.UtcNow;
            CaptureExecutionMemoryEnd(execution);
            if (execution.StartedAt.HasValue && execution.CompletedAt.HasValue)
            {
                execution.DurationMs = (execution.CompletedAt.Value - execution.StartedAt.Value).TotalMilliseconds;
            }
            try
            {
                await _executionStore.UpdateExecutionAsync(execution, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to persist final status for execution {ExecutionId}", execution.ExecutionId);
            }
        }
    }

    private static void CaptureExecutionMemoryStart(ExecutionRecord execution)
    {
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        execution.WorkingSetStartBytes = process.WorkingSet64;
        execution.ManagedHeapStartBytes = GC.GetTotalMemory(false);
    }

    private static void CaptureExecutionMemoryEnd(ExecutionRecord execution)
    {
        using var process = Process.GetCurrentProcess();
        process.Refresh();

        execution.WorkingSetEndBytes = process.WorkingSet64;
        execution.ManagedHeapEndBytes = GC.GetTotalMemory(false);

        if (execution.WorkingSetStartBytes.HasValue && execution.WorkingSetEndBytes.HasValue)
        {
            execution.WorkingSetDeltaBytes = execution.WorkingSetEndBytes.Value - execution.WorkingSetStartBytes.Value;
        }

        if (execution.ManagedHeapStartBytes.HasValue && execution.ManagedHeapEndBytes.HasValue)
        {
            execution.ManagedHeapDeltaBytes = execution.ManagedHeapEndBytes.Value - execution.ManagedHeapStartBytes.Value;
        }
    }
}
