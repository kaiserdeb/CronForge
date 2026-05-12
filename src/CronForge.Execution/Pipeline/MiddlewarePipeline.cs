using CronForge.Abstractions.Jobs;
using CronForge.Abstractions.Pipeline;

namespace CronForge.Execution.Pipeline;

public sealed class MiddlewarePipeline
{
    private readonly IReadOnlyList<IJobMiddleware> _middlewares;

    public MiddlewarePipeline(IEnumerable<IJobMiddleware> middlewares)
    {
        _middlewares = middlewares.ToList();
    }

    public Task ExecuteAsync(IJobExecutionContext context, IJob job, CancellationToken cancellationToken)
    {
        // Build the pipeline from innermost (job execution) to outermost (first middleware)
        JobMiddlewareDelegate pipeline = (ctx, ct) => job.ExecuteAsync(ctx, ct);

        for (int i = _middlewares.Count - 1; i >= 0; i--)
        {
            var middleware = _middlewares[i];
            var next = pipeline;
            pipeline = (ctx, ct) => middleware.InvokeAsync(ctx, next, ct);
        }

        return pipeline(context, cancellationToken);
    }
}
