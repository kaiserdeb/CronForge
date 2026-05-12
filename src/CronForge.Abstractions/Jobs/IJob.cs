namespace CronForge.Abstractions.Jobs;

public interface IJob
{
    Task ExecuteAsync(IJobExecutionContext context, CancellationToken cancellationToken);
}
