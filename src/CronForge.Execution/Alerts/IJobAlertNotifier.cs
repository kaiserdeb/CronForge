namespace CronForge.Execution.Alerts;

public interface IJobAlertNotifier
{
    Task NotifyAsync(JobAlert alert, CancellationToken cancellationToken = default);
}
