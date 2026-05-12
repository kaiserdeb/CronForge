using CronForge.Abstractions.Jobs;
using CronForge.Abstractions.Models;
using CronForge.Abstractions.Pipeline;
using CronForge.Execution.Context;
using Microsoft.Extensions.Logging;

namespace CronForge.Execution.Middleware;

public sealed class TimeoutMiddleware : IJobMiddleware
{
    private readonly ILogger<TimeoutMiddleware> _logger;

    public TimeoutMiddleware(ILogger<TimeoutMiddleware> logger)
    {
        _logger = logger;
    }

    public async Task InvokeAsync(IJobExecutionContext context, JobMiddlewareDelegate next, CancellationToken cancellationToken)
    {
        var timeout = context.JobDefinition.Timeout;
        if (timeout is null || timeout == TimeSpan.Zero)
        {
            await next(context, cancellationToken);
            return;
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout.Value);

        // Replace the cancellation token in context so the job sees the timeout token
        if (context is JobExecutionContext mutableContext)
        {
            mutableContext.CancellationToken = cts.Token;
        }

        try
        {
            await next(context, cts.Token);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            context.Execution.Status = ExecutionStatus.TimedOut;
            _logger.LogWarning("Job {JobId} execution {ExecutionId} timed out after {Timeout}",
                context.JobDefinition.JobId, context.Execution.ExecutionId, timeout.Value);
            await context.LogAsync($"Job timed out after {timeout.Value}", ExecutionLogLevel.Error);
            throw new TimeoutException($"Job {context.JobDefinition.JobId} timed out after {timeout.Value}");
        }
    }
}
