using CronForge.Persistence.Abstractions;
using CronForge.Extensions.Hosting;
using CronForge.Abstractions.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CronForge.Persistence.SqlServer;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddCronForgeSqlServerPersistence(
        this IServiceCollection services,
        Action<SqlServerPersistenceOptions> configure)
    {
        var options = new SqlServerPersistenceOptions();
        configure(options);
        options.Validate();

        services.AddSingleton(options);
        services.AddSingleton<SqlServerDb>();
        services.AddSingleton<IJobStore, SqlServerJobStore>();
        services.AddSingleton<ITriggerStore, SqlServerTriggerStore>();
        services.AddSingleton<IExecutionStore, SqlServerExecutionStore>();
        services.AddSingleton<IQueueStore, SqlServerQueueStore>();
        services.AddSingleton<ILogStore, SqlServerLogStore>();

        if (options.UseDurableDispatch)
            services.AddSingleton<IJobMessageChannel, SqlServerJobMessageChannel>();

        if (options.EnsureSchemaOnStartup)
            services.AddSingleton<IHostedService, SqlServerSchemaHostedService>();

        return services;
    }

    public static IServiceCollection AddCronForgeSqlServerQuickStart(
        this IServiceCollection services,
        Action<SqlServerPersistenceOptions> configurePersistence,
        Action<CronForgeBuilder>? configureCronForge = null)
    {
        services.AddCronForgeSqlServerPersistence(configurePersistence);
        services.AddCronForgeQuickStart(configureCronForge);
        return services;
    }
}
