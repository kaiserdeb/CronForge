using CronForge.Abstractions.Jobs;
using CronForge.Abstractions.Models;
using CronForge.Abstractions.Pipeline;
using Microsoft.Extensions.Logging;

namespace CronForge.Execution.Middleware;

public sealed class LoggingMiddleware : IJobMiddleware
{
    private readonly ILogger<LoggingMiddleware> _logger;

    public LoggingMiddleware(ILogger<LoggingMiddleware> logger)
    {
        _logger = logger;
    }

    public async Task InvokeAsync(IJobExecutionContext context, JobMiddlewareDelegate next, CancellationToken cancellationToken)
    {
        var jobId = context.JobDefinition.JobId;
        var executionId = context.Execution.ExecutionId;
        var triggerId = context.Trigger.TriggerId;

        using var scope = _logger.BeginScope(new Dictionary<string, object?>
        {
            ["job.id"] = jobId,
            ["execution.id"] = executionId,
            ["trigger.id"] = triggerId
        });

        _logger.LogInformation("Job execution starting");
        await context.LogAsync($"Job {jobId} execution {executionId} starting", ExecutionLogLevel.Information);

        try
        {
            await next(context, cancellationToken);

            _logger.LogInformation("Job execution completed");
            await context.LogAsync($"Job {jobId} execution {executionId} completed", ExecutionLogLevel.Information);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Job execution failed: {Error}", ex.Message);
            await context.LogAsync($"Job {jobId} execution {executionId} failed: {ex.Message}", ExecutionLogLevel.Error);
            throw;
        }
    }
}
