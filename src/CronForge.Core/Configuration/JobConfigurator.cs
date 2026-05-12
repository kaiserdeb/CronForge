using CronForge.Abstractions.Configuration;
using CronForge.Abstractions.Jobs;
using CronForge.Abstractions.Models;
using Cronos;
using System.Reflection;

namespace CronForge.Core.Configuration;

public sealed class JobConfigurator : IJobConfigurator
{
    private string? _jobId;
    private string? _jobName;
    private Type? _jobType;
    private string? _description;
    private bool _allowConcurrent = true;
    private string? _queueName;
    private int _maxRetryCount;
    private TimeSpan? _retryInitialDelay;
    private TimeSpan? _timeout;
    private string? _methodName;
    private readonly Dictionary<string, object?> _jobData = new();
    private readonly List<TriggerDefinition> _triggers = new();

    public IJobConfigurator WithIdentity(string jobId, string? jobName = null)
    {
        _jobId = jobId;
        _jobName = jobName ?? jobId;
        return this;
    }

    public IJobConfigurator OfType<TJob>() where TJob : IJob
    {
        _jobType = typeof(TJob);
        return this;
    }

    public IJobConfigurator OfType(Type jobType)
    {
        if (!typeof(IJob).IsAssignableFrom(jobType))
            throw new ArgumentException($"Type {jobType.Name} does not implement IJob", nameof(jobType));
        _jobType = jobType;
        return this;
    }

    public IJobConfigurator WithDescription(string description)
    {
        _description = description;
        return this;
    }

    public IJobConfigurator WithCronTrigger(string cronExpression, string? timeZoneId = null, Action<ITriggerConfigurator>? configure = null)
    {
        if (string.IsNullOrWhiteSpace(cronExpression))
            throw new ArgumentException("Cron expression cannot be empty.", nameof(cronExpression));

        try
        {
            _ = CronExpression.Parse(cronExpression, CronFormat.IncludeSeconds);
        }
        catch (Exception ex)
        {
            throw new ArgumentException(
                $"Invalid cron expression '{cronExpression}'. Expected a valid cron format with seconds support (e.g. '*/10 * * * * *').",
                nameof(cronExpression),
                ex);
        }

        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            try
            {
                _ = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            }
            catch (Exception ex)
            {
                throw new ArgumentException(
                    $"Invalid time zone id '{timeZoneId}'. Use a valid system time zone id (e.g. 'UTC').",
                    nameof(timeZoneId),
                    ex);
            }
        }

        var triggerConfig = new TriggerConfigurator();
        configure?.Invoke(triggerConfig);

        var trigger = new TriggerDefinition
        {
            TriggerId = triggerConfig.TriggerId ?? $"{_jobId}-trigger-{_triggers.Count + 1}",
            JobId = _jobId ?? throw new InvalidOperationException("WithIdentity must be called before WithCronTrigger"),
            CronExpression = cronExpression,
            TimeZoneId = timeZoneId,
            StartAt = triggerConfig.StartTime,
            EndAt = triggerConfig.EndTime,
            MisfirePolicy = triggerConfig.MisfirePolicy
        };

        _triggers.Add(trigger);
        return this;
    }

    public IJobConfigurator DisallowConcurrentExecution(string? queueName = null)
    {
        _allowConcurrent = false;
        _queueName = queueName;
        return this;
    }

    public IJobConfigurator WithRetry(int maxRetryCount, TimeSpan? initialDelay = null)
    {
        _maxRetryCount = maxRetryCount;
        _retryInitialDelay = initialDelay;
        return this;
    }

    public IJobConfigurator WithTimeout(TimeSpan timeout)
    {
        _timeout = timeout;
        return this;
    }

    public IJobConfigurator WithMethod(string methodName)
    {
        _methodName = methodName;
        return this;
    }

    public IJobConfigurator WithData(string key, object? value)
    {
        _jobData[key] = value;
        return this;
    }

    public (JobDefinition Job, IReadOnlyList<TriggerDefinition> Triggers) Build()
    {
        if (string.IsNullOrEmpty(_jobId))
            throw new InvalidOperationException("Job identity is required. Call WithIdentity().");

        if (_jobType is null)
            throw new InvalidOperationException("Job type is required. Call OfType<T>().");

        if (_triggers.Count == 0)
            throw new InvalidOperationException("At least one trigger is required. Call WithCronTrigger().");

        ValidateMethodName();

        var job = new JobDefinition
        {
            JobId = _jobId,
            JobName = _jobName,
            JobTypeAssemblyQualifiedName = _jobType.AssemblyQualifiedName!,
            Description = _description,
            AllowConcurrent = _allowConcurrent,
            QueueName = _queueName,
            MethodName = _methodName,
            MaxRetryCount = _maxRetryCount,
            RetryInitialDelay = _retryInitialDelay,
            Timeout = _timeout,
            JobData = new Dictionary<string, object?>(_jobData)
        };

        return (job, _triggers.AsReadOnly());
    }

    /// <summary>
    /// Builds the job definition without requiring triggers. Used for one-time ad-hoc executions.
    /// </summary>
    public (JobDefinition Job, IReadOnlyList<TriggerDefinition> Triggers) BuildWithoutTriggerValidation()
    {
        if (string.IsNullOrEmpty(_jobId))
            throw new InvalidOperationException("Job identity is required. Call WithIdentity().");

        if (_jobType is null)
            throw new InvalidOperationException("Job type is required. Call OfType<T>().");

        ValidateMethodName();

        var job = new JobDefinition
        {
            JobId = _jobId,
            JobName = _jobName,
            JobTypeAssemblyQualifiedName = _jobType.AssemblyQualifiedName!,
            Description = _description,
            AllowConcurrent = _allowConcurrent,
            QueueName = _queueName,
            MethodName = _methodName,
            MaxRetryCount = _maxRetryCount,
            RetryInitialDelay = _retryInitialDelay,
            Timeout = _timeout,
            JobData = new Dictionary<string, object?>(_jobData)
        };

        return (job, _triggers.AsReadOnly());
    }

    private void ValidateMethodName()
    {
        if (_jobType is null || string.IsNullOrWhiteSpace(_methodName))
            return;

        var method = _jobType.GetMethod(_methodName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (method is null)
            throw new InvalidOperationException(
                $"Method '{_methodName}' was not found on type '{_jobType.FullName}'. The method must be public and instance.");

        var parameters = method.GetParameters();
        var validSignature =
            (parameters.Length == 2
                && parameters[0].ParameterType == typeof(IJobExecutionContext)
                && parameters[1].ParameterType == typeof(CancellationToken))
            || (parameters.Length == 1 && parameters[0].ParameterType == typeof(CancellationToken))
            || (parameters.Length == 1 && parameters[0].ParameterType == typeof(IJobExecutionContext))
            || parameters.Length == 0;

        if (!validSignature)
        {
            throw new InvalidOperationException(
                $"Method '{method.Name}' on '{_jobType.FullName}' has an unsupported signature. " +
                "Supported signatures are: (IJobExecutionContext, CancellationToken), (CancellationToken), (IJobExecutionContext), ().");
        }
    }
}

internal sealed class TriggerConfigurator : ITriggerConfigurator
{
    public string? TriggerId { get; private set; }
    public DateTimeOffset? StartTime { get; private set; }
    public DateTimeOffset? EndTime { get; private set; }
    public MisfirePolicy MisfirePolicy { get; private set; } = MisfirePolicy.FireNow;

    public ITriggerConfigurator WithIdentity(string triggerId)
    {
        TriggerId = triggerId;
        return this;
    }

    public ITriggerConfigurator StartAt(DateTimeOffset startTime)
    {
        StartTime = startTime;
        return this;
    }

    public ITriggerConfigurator EndAt(DateTimeOffset endTime)
    {
        EndTime = endTime;
        return this;
    }

    public ITriggerConfigurator WithMisfirePolicy(MisfirePolicy misfirePolicy)
    {
        MisfirePolicy = misfirePolicy;
        return this;
    }
}
