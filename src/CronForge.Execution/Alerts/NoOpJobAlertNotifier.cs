namespace CronForge.Execution.Alerts;

public sealed class NoOpJobAlertNotifier : IJobAlertNotifier
{
    public Task NotifyAsync(JobAlert alert, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
