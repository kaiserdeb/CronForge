using CronForge.Abstractions.Configuration;
using CronForge.Abstractions.Messaging;
using CronForge.Abstractions.Models;
using CronForge.Execution.Executor;
using CronForge.Persistence.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CronForge.Core.Messaging;

public sealed class JobMessageConsumer : BackgroundService
{
    private readonly IJobMessageChannel _channel;
    private readonly IJobStore _jobStore;
    private readonly ITriggerStore _triggerStore;
    private readonly IExecutionStore _executionStore;
    private readonly JobExecutor _jobExecutor;
    private readonly CronForgeOptions _options;
    private readonly ILogger<JobMessageConsumer> _logger;

    public JobMessageConsumer(
        IJobMessageChannel channel,
        IJobStore jobStore,
        ITriggerStore triggerStore,
        IExecutionStore executionStore,
        JobExecutor jobExecutor,
        IOptions<CronForgeOptions> options,
        ILogger<JobMessageConsumer> logger)
    {
        _channel = channel;
        _jobStore = jobStore;
        _triggerStore = triggerStore;
        _executionStore = executionStore;
        _jobExecutor = jobExecutor;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("JobMessageConsumer started, listening for on-demand jobs");

        await foreach (var message in _channel.ConsumeAsync(stoppingToken))
        {
            try
            {
                await ProcessMessageAsync(message, stoppingToken);
                await _channel.CompleteAsync(message, stoppingToken);
            }
            catch (Exception ex)
            {
                await _channel.AbandonAsync(message, ex.Message, stoppingToken);
                _logger.LogError(ex, "Error processing job message {MessageId}", message.MessageId);
            }
        }
    }

    private async Task ProcessMessageAsync(JobMessage message, CancellationToken ct)
    {
        JobDefinition? jobDefinition;
        TriggerDefinition trigger;

        if (!string.IsNullOrEmpty(message.JobId))
        {
            // Registered job — look up from store
            jobDefinition = await _jobStore.GetJobAsync(message.JobId, ct);
            if (jobDefinition is null)
            {
                _logger.LogWarning("On-demand job {JobId} not found in store", message.JobId);
                return;
            }

            var triggers = await _triggerStore.GetTriggersForJobAsync(message.JobId, ct);
            trigger = triggers.FirstOrDefault() ?? new TriggerDefinition
            {
                TriggerId = $"ondemand-{message.MessageId}",
                JobId = message.JobId,
                CronExpression = "* * * * *", // placeholder
                State = TriggerState.Active
            };
        }
        else if (!string.IsNullOrEmpty(message.JobTypeName))
        {
            // Ad-hoc job — create a transient definition
            var jobId = $"adhoc-{message.MessageId}";
            jobDefinition = new JobDefinition
            {
                JobId = jobId,
                JobName = $"Ad-hoc: {message.JobTypeName}",
                JobTypeAssemblyQualifiedName = message.JobTypeName,
                MethodName = message.MethodName,
                JobData = new Dictionary<string, object?>(message.Data)
            };

            trigger = new TriggerDefinition
            {
                TriggerId = $"ondemand-{message.MessageId}",
                JobId = jobId,
                CronExpression = "* * * * *",
                State = TriggerState.Active
            };
        }
        else
        {
            _logger.LogWarning("Job message {MessageId} has no JobId or JobTypeName", message.MessageId);
            return;
        }

        var execution = new ExecutionRecord
        {
            ExecutionId = Guid.NewGuid().ToString("N"),
            JobId = jobDefinition.JobId,
            TriggerId = trigger.TriggerId,
            ExecutionKey = string.IsNullOrWhiteSpace(message.IdempotencyKey)
                ? $"ondemand|{message.MessageId}"
                : $"ondemand|{message.IdempotencyKey}",
            FencingToken = await _executionStore.GetNextFencingTokenAsync(jobDefinition.JobId, ct),
            Status = ExecutionStatus.Queued,
            ScheduledFireTime = DateTimeOffset.UtcNow,
            NodeId = _options.NodeId
        };

        var existing = await _executionStore.GetExecutionByKeyAsync(execution.ExecutionKey, ct);
        if (existing is not null)
        {
            _logger.LogInformation("Skipping duplicate on-demand execution for message {MessageId}", message.MessageId);
            return;
        }

        try
        {
            await _executionStore.SaveExecutionAsync(execution, ct);
        }
        catch (Exception)
        {
            var persisted = await _executionStore.GetExecutionByKeyAsync(execution.ExecutionKey!, ct);
            if (persisted is not null)
            {
                _logger.LogInformation("Skipping duplicate on-demand execution for message {MessageId}", message.MessageId);
                return;
            }

            throw;
        }

        _logger.LogInformation("Executing on-demand job {JobId}, execution {ExecutionId}",
            jobDefinition.JobId, execution.ExecutionId);

        await _jobExecutor.ExecuteAsync(jobDefinition, trigger, execution, ct);
    }
}
