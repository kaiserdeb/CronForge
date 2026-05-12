using CronForge.Abstractions.Jobs;

namespace CronForge.Example.Jobs;

public sealed class HeartbeatJob : IJob
{
    public async Task ExecuteAsync(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        await context.LogAsync($"Heartbeat from node {context.Execution.NodeId} at {DateTimeOffset.UtcNow:O}");
        await Task.Delay(100, cancellationToken);
        await context.LogAsync("Heartbeat completed");
    }
}
