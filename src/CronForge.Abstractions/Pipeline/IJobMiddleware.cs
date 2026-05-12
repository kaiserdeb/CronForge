using CronForge.Abstractions.Jobs;

namespace CronForge.Abstractions.Pipeline;

public delegate Task JobMiddlewareDelegate(IJobExecutionContext context, CancellationToken cancellationToken);

public interface IJobMiddleware
{
    Task InvokeAsync(IJobExecutionContext context, JobMiddlewareDelegate next, CancellationToken cancellationToken);
}
