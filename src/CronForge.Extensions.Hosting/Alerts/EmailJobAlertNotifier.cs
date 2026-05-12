using System.Net;
using System.Net.Mail;
using CronForge.Execution.Alerts;

namespace CronForge.Extensions.Hosting.Alerts;

internal sealed class EmailJobAlertNotifier : IJobAlertNotifier
{
    private readonly EmailAlertOptions _options;

    public EmailJobAlertNotifier(EmailAlertOptions options)
    {
        _options = options;
    }

    public async Task NotifyAsync(JobAlert alert, CancellationToken cancellationToken = default)
    {
        using var message = new MailMessage(_options.From, _options.To)
        {
            Subject = $"{_options.SubjectPrefix} Job {alert.Status}: {alert.JobId}",
            Body =
                $"JobId: {alert.JobId}\n" +
                $"ExecutionId: {alert.ExecutionId}\n" +
                $"Status: {alert.Status}\n" +
                $"NodeId: {alert.NodeId}\n" +
                $"Timestamp: {alert.Timestamp:O}\n" +
                $"Error: {alert.ErrorMessage}"
        };

        using var smtp = new SmtpClient(_options.Host, _options.Port)
        {
            EnableSsl = _options.EnableSsl
        };

        if (!string.IsNullOrWhiteSpace(_options.Username))
        {
            smtp.Credentials = new NetworkCredential(_options.Username, _options.Password);
        }

        await smtp.SendMailAsync(message, cancellationToken);
    }
}
