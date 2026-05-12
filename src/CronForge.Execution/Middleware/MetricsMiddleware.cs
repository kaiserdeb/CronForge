using System.Diagnostics;
using CronForge.Abstractions.Jobs;
using CronForge.Abstractions.Pipeline;
using CronForge.Metrics;

namespace CronForge.Execution.Middleware;

public sealed class MetricsMiddleware : IJobMiddleware
{
    private readonly ICronForgeMetrics _metrics;

    public MetricsMiddleware(ICronForgeMetrics metrics)
    {
        _metrics = metrics;
    }

    public async Task InvokeAsync(IJobExecutionContext context, JobMiddlewareDelegate next, CancellationToken cancellationToken)
    {
        var jobId = context.JobDefinition.JobId;
        using var activity = CronForgeActivitySource.Source.StartActivity($"Job:{jobId}");
        activity?.SetTag("job.id", jobId);
        activity?.SetTag("execution.id", context.Execution.ExecutionId);

        _metrics.JobStarted(jobId);
        var sw = Stopwatch.StartNew();

        try
        {
            await next(context, cancellationToken);
            sw.Stop();
            _metrics.JobCompleted(jobId, sw.Elapsed);
        }
        catch (Exception)
        {
            sw.Stop();
            _metrics.JobFailed(jobId, sw.Elapsed);
            throw;
        }
    }
}
