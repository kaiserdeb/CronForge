namespace CronForge.Extensions.Hosting.Alerts;

public sealed class WebhookAlertOptions
{
    public string Url { get; set; } = string.Empty;
    public string? BearerToken { get; set; }
}
