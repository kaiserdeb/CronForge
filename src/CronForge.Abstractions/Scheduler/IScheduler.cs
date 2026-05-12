using CronForge.Abstractions.Configuration;

namespace CronForge.Abstractions.Scheduler;

public interface IScheduler
{
    Task StartAsync(CancellationToken cancellationToken);
    Task StopAsync(CancellationToken cancellationToken);
    Task<string> ScheduleJobAsync(Action<IJobConfigurator> configure, CancellationToken cancellationToken = default);
    Task PauseJobAsync(string jobId, CancellationToken cancellationToken = default);
    Task ResumeJobAsync(string jobId, CancellationToken cancellationToken = default);
    Task TriggerJobAsync(string jobId, CancellationToken cancellationToken = default);
    Task DeleteJobAsync(string jobId, CancellationToken cancellationToken = default);
    Task<string> ExecuteOnceAsync(Action<IJobConfigurator> configure, CancellationToken cancellationToken = default);
}
