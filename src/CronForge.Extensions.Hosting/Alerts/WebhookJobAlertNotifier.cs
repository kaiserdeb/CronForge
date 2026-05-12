using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CronForge.Execution.Alerts;
using Microsoft.Extensions.Logging;

namespace CronForge.Extensions.Hosting.Alerts;

internal sealed class WebhookJobAlertNotifier : IJobAlertNotifier
{
    private readonly HttpClient _httpClient;
    private readonly WebhookAlertOptions _options;
    private readonly ILogger<WebhookJobAlertNotifier> _logger;

    public WebhookJobAlertNotifier(
        HttpClient httpClient,
        WebhookAlertOptions options,
        ILogger<WebhookJobAlertNotifier> logger)
    {
        _httpClient = httpClient;
        _options = options;
        _logger = logger;
    }

    public async Task NotifyAsync(JobAlert alert, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.Url))
            return;

        var body = JsonSerializer.Serialize(alert);
        using var request = new HttpRequestMessage(HttpMethod.Post, _options.Url)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrWhiteSpace(_options.BearerToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.BearerToken);
        }

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Webhook alert failed with status {StatusCode}", (int)response.StatusCode);
        }
    }
}
