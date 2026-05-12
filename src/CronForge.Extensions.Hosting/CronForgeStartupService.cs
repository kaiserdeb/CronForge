using CronForge.Abstractions.Configuration;
using CronForge.Abstractions.Scheduler;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CronForge.Extensions.Hosting;

/// <summary>
/// Registers jobs configured via AddJob() at application startup, before the scheduler begins polling.
/// </summary>
internal sealed class CronForgeStartupService : IHostedService
{
    private readonly IScheduler _scheduler;
    private readonly IEnumerable<Action<IJobConfigurator>> _jobConfigurations;
    private readonly ILogger<CronForgeStartupService> _logger;

    public CronForgeStartupService(
        IScheduler scheduler,
        IEnumerable<Action<IJobConfigurator>> jobConfigurations,
        ILogger<CronForgeStartupService> logger)
    {
        _scheduler = scheduler;
        _jobConfigurations = jobConfigurations;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var config in _jobConfigurations)
        {
            try
            {
                var jobId = await _scheduler.ScheduleJobAsync(config, cancellationToken);
                _logger.LogInformation("Registered job {JobId} during startup", jobId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to register job during startup");
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
