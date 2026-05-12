using CronForge.DistributedLock.Abstractions;
using CronForge.Extensions.Hosting;
using CronForge.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CronForge.Persistence.InMemory;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddCronForgeInMemoryPersistence(this IServiceCollection services)
    {
        services.AddSingleton<IJobStore, InMemoryJobStore>();
        services.AddSingleton<ITriggerStore, InMemoryTriggerStore>();
        services.AddSingleton<IExecutionStore, InMemoryExecutionStore>();
        services.AddSingleton<IQueueStore, InMemoryQueueStore>();
        services.AddSingleton<ILogStore, InMemoryLogStore>();
        services.AddSingleton<IDistributedLockProvider, InMemoryLockProvider>();
        return services;
    }

    public static IServiceCollection AddCronForgeInMemoryQuickStart(
        this IServiceCollection services,
        Action<CronForgeBuilder>? configure = null)
    {
        services.AddCronForgeInMemoryPersistence();
        services.AddCronForgeQuickStart(configure);
        return services;
    }
}
