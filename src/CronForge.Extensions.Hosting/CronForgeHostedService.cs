using CronForge.Abstractions.Scheduler;
using Microsoft.Extensions.Hosting;

namespace CronForge.Extensions.Hosting;

public sealed class CronForgeHostedService : BackgroundService
{
    private readonly IScheduler _scheduler;

    public CronForgeHostedService(IScheduler scheduler)
    {
        _scheduler = scheduler;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _scheduler.StartAsync(stoppingToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await _scheduler.StopAsync(cancellationToken);
        await base.StopAsync(cancellationToken);
    }
}
