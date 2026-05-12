using CronForge.Execution.Middleware;
using Microsoft.Extensions.DependencyInjection;

namespace CronForge.Extensions.Hosting;

public static class CronForgeQuickStartExtensions
{
    public static IServiceCollection AddCronForgeQuickStart(
        this IServiceCollection services,
        Action<CronForgeBuilder>? configure = null)
    {
        return services.AddCronForge(forge =>
        {
            forge.UseMiddleware<LoggingMiddleware>();
            forge.UseMiddleware<MetricsMiddleware>();
            forge.UseMiddleware<AlertingMiddleware>();
            forge.UseMiddleware<RetryMiddleware>();
            forge.UseMiddleware<TimeoutMiddleware>();
            configure?.Invoke(forge);
        });
    }
}
