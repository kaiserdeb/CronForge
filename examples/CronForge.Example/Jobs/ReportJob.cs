using CronForge.Abstractions.Jobs;
using CronForge.Abstractions.Models;

namespace CronForge.Example.Jobs;

public sealed class ReportJob : IJob
{
    public async Task ExecuteAsync(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        await context.LogAsync("Starting report generation...");

        // Simulate work
        for (int i = 1; i <= 5; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await context.LogAsync($"Processing step {i}/5...");
            await Task.Delay(500, cancellationToken);
        }

        await context.LogAsync("Report generation completed", ExecutionLogLevel.Information);
    }
}
