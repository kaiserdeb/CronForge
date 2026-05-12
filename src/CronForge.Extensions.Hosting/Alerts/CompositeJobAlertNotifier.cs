using CronForge.Execution.Alerts;

namespace CronForge.Extensions.Hosting.Alerts;

internal sealed class CompositeJobAlertNotifier : IJobAlertNotifier
{
    private readonly IReadOnlyList<IJobAlertNotifier> _notifiers;

    public CompositeJobAlertNotifier(IEnumerable<IJobAlertNotifier> notifiers)
    {
        _notifiers = notifiers.ToList();
    }

    public async Task NotifyAsync(JobAlert alert, CancellationToken cancellationToken = default)
    {
        foreach (var notifier in _notifiers)
        {
            await notifier.NotifyAsync(alert, cancellationToken);
        }
    }
}
