using CronForge.Abstractions.Configuration;
using CronForge.Abstractions.Pipeline;
using Microsoft.Extensions.DependencyInjection;

namespace CronForge.Extensions.Hosting;

public sealed class CronForgeBuilder
{
    internal IServiceCollection Services { get; }
    internal List<Action<IJobConfigurator>> JobConfigurations { get; } = new();
    internal List<Type> MiddlewareTypes { get; } = new();
    internal string? PluginsPath { get; private set; }

    public CronForgeBuilder(IServiceCollection services)
    {
        Services = services;
    }

    public CronForgeBuilder AddJob(Action<IJobConfigurator> configure)
    {
        JobConfigurations.Add(configure);
        return this;
    }

    public CronForgeBuilder UseMiddleware<TMiddleware>() where TMiddleware : class, IJobMiddleware
    {
        MiddlewareTypes.Add(typeof(TMiddleware));
        Services.AddTransient(typeof(TMiddleware));
        return this;
    }

    public CronForgeBuilder UsePlugins(string? pluginsPath = null)
    {
        PluginsPath = pluginsPath ?? "./plugins";
        return this;
    }

    public CronForgeBuilder ConfigureOptions(Action<CronForgeOptions> configure)
    {
        Services.Configure(configure);
        return this;
    }
}
