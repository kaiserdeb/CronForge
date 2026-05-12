using CronForge.Execution.Alerts;
using Microsoft.Extensions.DependencyInjection;

namespace CronForge.Extensions.Hosting.Alerts;

public static class AlertServiceCollectionExtensions
{
    public static IServiceCollection AddCronForgeWebhookAlerts(
        this IServiceCollection services,
        Action<WebhookAlertOptions> configure)
    {
        var options = new WebhookAlertOptions();
        configure(options);

        if (string.IsNullOrWhiteSpace(options.Url))
            throw new InvalidOperationException("Webhook URL is required for AddCronForgeWebhookAlerts.");

        services.AddSingleton(options);
        services.AddSingleton(new HttpClient());
        services.AddSingleton<WebhookJobAlertNotifier>();
        services.AddSingleton<IJobAlertNotifier>(sp => sp.GetRequiredService<WebhookJobAlertNotifier>());
        return services;
    }

    public static IServiceCollection AddCronForgeEmailAlerts(
        this IServiceCollection services,
        Action<EmailAlertOptions> configure)
    {
        var options = new EmailAlertOptions();
        configure(options);

        services.AddSingleton(options);
        services.AddSingleton<EmailJobAlertNotifier>();
        services.AddSingleton<IJobAlertNotifier>(sp => sp.GetRequiredService<EmailJobAlertNotifier>());
        return services;
    }
}
