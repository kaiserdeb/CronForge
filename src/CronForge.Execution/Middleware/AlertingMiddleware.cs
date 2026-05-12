using CronForge.Abstractions.Jobs;
using CronForge.Abstractions.Models;
using CronForge.Abstractions.Pipeline;
using CronForge.Execution.Alerts;
using Microsoft.Extensions.Logging;

namespace CronForge.Execution.Middleware;

public sealed class AlertingMiddleware : IJobMiddleware
{
    private readonly IJobAlertNotifier _notifier;
    private readonly ILogger<AlertingMiddleware> _logger;

    public AlertingMiddleware(IJobAlertNotifier notifier, ILogger<AlertingMiddleware> logger)
    {
        _notifier = notifier;
        _logger = logger;
    }

    public async Task InvokeAsync(IJobExecutionContext context, JobMiddlewareDelegate next, CancellationToken cancellationToken)
    {
        try
        {
            await next(context, cancellationToken);
        }
        catch (Exception ex)
        {
            var status = ex is TimeoutException ? ExecutionStatus.TimedOut : ExecutionStatus.Failed;
            await NotifySafeAsync(context, status, ex.Message, cancellationToken);
            throw;
        }
    }

    private async Task NotifySafeAsync(
        IJobExecutionContext context,
        ExecutionStatus status,
        string? errorMessage,
        CancellationToken cancellationToken)
    {
        try
        {
            await _notifier.NotifyAsync(new JobAlert
            {
                JobId = context.JobDefinition.JobId,
                ExecutionId = context.Execution.ExecutionId,
                Status = status,
                ErrorMessage = errorMessage,
                NodeId = context.Execution.NodeId
            }, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Failed sending alert for job {JobId}, execution {ExecutionId}",
                context.JobDefinition.JobId,
                context.Execution.ExecutionId);
        }
    }
}
