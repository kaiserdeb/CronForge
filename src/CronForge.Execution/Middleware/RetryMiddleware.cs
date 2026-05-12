using CronForge.Abstractions.Jobs;
using CronForge.Abstractions.Models;
using CronForge.Abstractions.Pipeline;
using CronForge.Metrics;
using Microsoft.Extensions.Logging;

namespace CronForge.Execution.Middleware;

public sealed class RetryMiddleware : IJobMiddleware
{
    private readonly ICronForgeMetrics _metrics;
    private readonly ILogger<RetryMiddleware> _logger;

    public RetryMiddleware(ICronForgeMetrics metrics, ILogger<RetryMiddleware> logger)
    {
        _metrics = metrics;
        _logger = logger;
    }

    public async Task InvokeAsync(IJobExecutionContext context, JobMiddlewareDelegate next, CancellationToken cancellationToken)
    {
        var maxRetries = context.JobDefinition.MaxRetryCount;
        if (maxRetries <= 0)
        {
            await next(context, cancellationToken);
            return;
        }

        var initialDelay = context.JobDefinition.RetryInitialDelay ?? TimeSpan.FromSeconds(1);
        var attempt = 0;

        while (true)
        {
            try
            {
                await next(context, cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                attempt++;
                context.Execution.RetryCount = attempt;

                if (attempt > maxRetries)
                {
                    _logger.LogWarning(ex, "Job {JobId} failed after {Attempts} retries", context.JobDefinition.JobId, attempt - 1);
                    throw;
                }

                _metrics.JobRetrying(context.JobDefinition.JobId, attempt);
                var delay = TimeSpan.FromMilliseconds(initialDelay.TotalMilliseconds * Math.Pow(2, attempt - 1));
                var cappedDelay = TimeSpan.FromMinutes(Math.Min(delay.TotalMinutes, 5));

                _logger.LogWarning(ex, "Job {JobId} attempt {Attempt}/{MaxRetries} failed, retrying in {Delay}ms",
                    context.JobDefinition.JobId, attempt, maxRetries, cappedDelay.TotalMilliseconds);

                await context.LogAsync(
                    $"Retry attempt {attempt}/{maxRetries} after {cappedDelay.TotalMilliseconds}ms delay: {ex.Message}",
                    ExecutionLogLevel.Warning);

                await Task.Delay(cappedDelay, cancellationToken);
            }
        }
    }
}
