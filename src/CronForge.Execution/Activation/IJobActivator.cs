using CronForge.Abstractions.Jobs;

namespace CronForge.Execution.Activation;

public interface IJobActivator
{
    IJob ActivateJob(IServiceProvider serviceProvider, Type jobType);
}
