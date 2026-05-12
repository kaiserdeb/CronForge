using CronForge.Abstractions.Jobs;

namespace CronForge.Abstractions.Configuration;

public interface IJobConfigurator
{
    IJobConfigurator WithIdentity(string jobId, string? jobName = null);
    IJobConfigurator OfType<TJob>() where TJob : IJob;
    IJobConfigurator OfType(Type jobType);
    IJobConfigurator WithDescription(string description);
    IJobConfigurator WithCronTrigger(string cronExpression, string? timeZoneId = null, Action<ITriggerConfigurator>? configure = null);
    IJobConfigurator DisallowConcurrentExecution(string? queueName = null);
    IJobConfigurator WithRetry(int maxRetryCount, TimeSpan? initialDelay = null);
    IJobConfigurator WithTimeout(TimeSpan timeout);
    IJobConfigurator WithMethod(string methodName);
    IJobConfigurator WithData(string key, object? value);
}
