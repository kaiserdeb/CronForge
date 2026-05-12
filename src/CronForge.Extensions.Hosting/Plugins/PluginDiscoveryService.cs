using CronForge.Abstractions.Configuration;
using CronForge.Abstractions.Scheduler;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CronForge.Extensions.Hosting.Plugins;

/// <summary>
/// Discovers IJob types with [CronJob] attributes from loaded plugins and registers them at startup.
/// </summary>
internal sealed class PluginDiscoveryService : IHostedService
{
    private readonly PluginLoader _pluginLoader;
    private readonly IScheduler _scheduler;
    private readonly ILogger<PluginDiscoveryService> _logger;

    public PluginDiscoveryService(
        PluginLoader pluginLoader,
        IScheduler scheduler,
        ILogger<PluginDiscoveryService> logger)
    {
        _pluginLoader = pluginLoader;
        _scheduler = scheduler;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var jobTypes = _pluginLoader.GetDiscoveredJobTypes();
        _logger.LogInformation("PluginDiscoveryService scanning {Count} job types for [CronJob] attributes", jobTypes.Count);

        foreach (var jobType in jobTypes)
        {
            var attribute = (CronJobAttribute?)Attribute.GetCustomAttribute(jobType, typeof(CronJobAttribute));
            if (attribute is null) continue;

            try
            {
                var jobId = attribute.JobId ?? jobType.Name;
                var methodName = attribute.MethodName;

                await _scheduler.ScheduleJobAsync(job =>
                {
                    job.WithIdentity(jobId, attribute.JobName ?? jobId)
                       .OfType(jobType)
                       .WithCronTrigger(attribute.CronExpression, attribute.TimeZoneId);

                    if (!string.IsNullOrEmpty(attribute.Description))
                        job.WithDescription(attribute.Description);

                    if (!attribute.AllowConcurrent)
                        job.DisallowConcurrentExecution(attribute.QueueName);

                    if (attribute.MaxRetryCount > 0)
                        job.WithRetry(attribute.MaxRetryCount, TimeSpan.FromSeconds(attribute.RetryInitialDelaySeconds));

                    if (attribute.TimeoutSeconds > 0)
                        job.WithTimeout(TimeSpan.FromSeconds(attribute.TimeoutSeconds));

                    if (!string.IsNullOrEmpty(methodName))
                        job.WithMethod(methodName);
                }, cancellationToken);

                _logger.LogInformation("Registered plugin job '{JobId}' ({Type}) from [CronJob] attribute",
                    jobId, jobType.FullName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to register plugin job from type {Type}", jobType.FullName);
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
