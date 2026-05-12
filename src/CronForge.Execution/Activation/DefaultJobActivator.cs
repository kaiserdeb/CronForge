using CronForge.Abstractions.Jobs;
using Microsoft.Extensions.DependencyInjection;

namespace CronForge.Execution.Activation;

public sealed class DefaultJobActivator : IJobActivator
{
    public IJob ActivateJob(IServiceProvider serviceProvider, Type jobType)
    {
        return (IJob)ActivatorUtilities.CreateInstance(serviceProvider, jobType);
    }
}
