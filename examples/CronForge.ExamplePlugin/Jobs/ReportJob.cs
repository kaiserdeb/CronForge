using CronForge.Abstractions.Configuration;
using CronForge.Abstractions.Jobs;
using CronForge.Abstractions.Models;

namespace CronForge.ExamplePlugin.Jobs;

[CronJob("*/30 * * * * *",
    JobId = "report-generator",
    Description = "Generates reports every 30 seconds",
    AllowConcurrent = false,
    QueueName = "reports",
    MaxRetryCount = 3,
    RetryInitialDelaySeconds = 2,
    TimeoutSeconds = 20)]
public sealed class ReportJob : IJob
{
    public async Task ExecuteAsync(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        await context.LogAsync("Starting report generation (default method)...");
        var random = new Random();

        for (int i = 1; i <= 5; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var lists = new List<List<string>>();
            long totalSize = 0;
            const long targetBytes = 10 * 1024 * 1024;

            while (totalSize < targetBytes)
            {
                var chunk = new List<string>();
                for (int j = 0; j < random.Next(50, 200); j++)
                {
                    var str = new string('x', random.Next(500, 2000));
                    chunk.Add(str);
                    totalSize += str.Length * sizeof(char);
                }
                lists.Add(chunk);
            }

            await context.LogAsync($"Processing step {i}/5 — allocated ~10 MB...");
            await Task.Delay(10000, cancellationToken);
        }

        await context.LogAsync("Report generation completed", ExecutionLogLevel.Information);
    }

    /// <summary>
    /// Custom method that can be invoked via MethodName configuration in DB or API.
    /// </summary>
    public async Task GenerateMonthlyReport(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        await context.LogAsync("Starting MONTHLY report generation...");


        var random = new Random();

        for (int i = 1; i <= 3; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var lists = new List<List<string>>();
            long totalSize = 0;
            const long targetBytes = 10 * 1024 * 1024;

            while (totalSize < targetBytes)
            {
                var chunk = new List<string>();
                for (int j = 0; j < random.Next(50, 200); j++)
                {
                    var str = new string('x', random.Next(500, 2000));
                    chunk.Add(str);
                    totalSize += str.Length * sizeof(char);
                }
                lists.Add(chunk);
            }

            await context.LogAsync($"Monthly report step {i}/3 — allocated ~10 MB...");
            await Task.Delay(10000, cancellationToken);
        }

        await context.LogAsync("Monthly report completed");
    }
}
