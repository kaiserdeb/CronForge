using CronForge.Persistence.Abstractions;
using CronForge.Extensions.Hosting;
using CronForge.Abstractions.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CronForge.Persistence.PostgreSql;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddCronForgePostgreSqlPersistence(
        this IServiceCollection services,
        Action<PostgreSqlPersistenceOptions> configure)
    {
        var options = new PostgreSqlPersistenceOptions();
        configure(options);
        options.Validate();

        services.AddSingleton(options);
        services.AddSingleton<PostgreSqlDb>();
        services.AddSingleton<IJobStore, PostgreSqlJobStore>();
        services.AddSingleton<ITriggerStore, PostgreSqlTriggerStore>();
        services.AddSingleton<IExecutionStore, PostgreSqlExecutionStore>();
        services.AddSingleton<IQueueStore, PostgreSqlQueueStore>();
        services.AddSingleton<ILogStore, PostgreSqlLogStore>();

        if (options.UseDurableDispatch)
            services.AddSingleton<IJobMessageChannel, PostgreSqlJobMessageChannel>();

        if (options.EnsureSchemaOnStartup)
            services.AddSingleton<IHostedService, PostgreSqlSchemaHostedService>();

        return services;
    }

    public static IServiceCollection AddCronForgePostgreSqlQuickStart(
        this IServiceCollection services,
        Action<PostgreSqlPersistenceOptions> configurePersistence,
        Action<CronForgeBuilder>? configureCronForge = null)
    {
        services.AddCronForgePostgreSqlPersistence(configurePersistence);
        services.AddCronForgeQuickStart(configureCronForge);
        return services;
    }
}
