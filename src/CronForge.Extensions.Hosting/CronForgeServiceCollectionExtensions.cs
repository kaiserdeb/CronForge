using CronForge.Abstractions.Configuration;
using CronForge.Abstractions.Messaging;
using CronForge.Abstractions.Pipeline;
using CronForge.Abstractions.Scheduler;
using CronForge.Core.Messaging;
using CronForge.Core.Scheduling;
using CronForge.DistributedLock.Abstractions;
using CronForge.Execution.Activation;
using CronForge.Execution.Alerts;
using CronForge.Execution.Pipeline;
using CronForge.Execution.Executor;
using CronForge.Extensions.Hosting.Plugins;
using CronForge.Metrics;
using Microsoft.Extensions.DependencyInjection;

namespace CronForge.Extensions.Hosting;

public static class CronForgeServiceCollectionExtensions
{
    public static IServiceCollection AddCronForge(this IServiceCollection services, Action<CronForgeBuilder> configure)
    {
        var builder = new CronForgeBuilder(services);
        configure(builder);

        // Core services
        services.AddSingleton<TriggerEvaluator>();
        services.AddSingleton<IJobActivator, DefaultJobActivator>();
        services.AddSingleton<JobExecutor>();

        // Messaging — Channel<T> by default
        services.TryAddSingleton<IJobMessageChannel, ChannelJobMessageBus>();
        services.AddSingleton<IJobDispatcher, JobDispatcher>();

        // Scheduler (depends on IJobDispatcher)
        services.AddSingleton<IScheduler, SchedulerEngine>();
        services.AddSingleton<ICronForgeRuntime>(sp => (ICronForgeRuntime)sp.GetRequiredService<IScheduler>());

        // Metrics
        services.AddSingleton<CronForgeMetrics>();
        services.AddSingleton<ICronForgeMetrics>(sp => sp.GetRequiredService<CronForgeMetrics>());
        services.AddSingleton<IProcessMetricsSnapshotAccessor>(sp => sp.GetRequiredService<CronForgeMetrics>());

        // Alerts (NoOp by default)
        services.TryAddSingleton<IJobAlertNotifier, NoOpJobAlertNotifier>();

        // Default lock provider (NoOp) if none registered
        services.TryAddSingleton<IDistributedLockProvider, NoOpDistributedLockProvider>();

        // Options
        services.AddOptions<CronForgeOptions>();

        // Middleware pipeline
        services.AddSingleton<MiddlewarePipeline>(sp =>
        {
            var middlewares = builder.MiddlewareTypes
                .Select(t => (IJobMiddleware)sp.GetRequiredService(t))
                .ToList();
            return new MiddlewarePipeline(middlewares);
        });

        // Plugin loading
        if (builder.PluginsPath is not null)
        {
            services.AddSingleton<PluginLoader>();
            services.AddSingleton<IJobTypeResolver>(sp => sp.GetRequiredService<PluginLoader>());

            // Register a startup action to load plugins
            services.AddSingleton(new PluginLoadAction(builder.PluginsPath));
            services.AddHostedService<PluginLoadHostedService>();
            services.AddHostedService<PluginDiscoveryService>();
        }

        // Job configurations for startup registration
        foreach (var jobConfig in builder.JobConfigurations)
        {
            services.AddSingleton<Action<IJobConfigurator>>(jobConfig);
        }

        // Hosted services
        services.AddHostedService<CronForgeStartupService>();
        services.AddHostedService<JobMessageConsumer>();
        services.AddHostedService<CronForgeRetentionHostedService>();
        services.AddHostedService<ProcessMetricsHostedService>();
        services.AddHostedService<CronForgeHostedService>();

        return services;
    }

    private static void TryAddSingleton<TService, TImplementation>(this IServiceCollection services)
        where TService : class
        where TImplementation : class, TService
    {
        if (!services.Any(sd => sd.ServiceType == typeof(TService)))
        {
            services.AddSingleton<TService, TImplementation>();
        }
    }
}

internal record PluginLoadAction(string PluginsPath);

/// <summary>
/// Loads plugin assemblies at startup before discovery and scheduling services run.
/// </summary>
internal sealed class PluginLoadHostedService : Microsoft.Extensions.Hosting.IHostedService
{
    private readonly PluginLoader _pluginLoader;
    private readonly PluginLoadAction _action;

    public PluginLoadHostedService(PluginLoader pluginLoader, PluginLoadAction action)
    {
        _pluginLoader = pluginLoader;
        _action = action;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _pluginLoader.LoadPlugins(_action.PluginsPath);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
