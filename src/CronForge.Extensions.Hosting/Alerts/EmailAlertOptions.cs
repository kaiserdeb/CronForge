namespace CronForge.Extensions.Hosting.Alerts;

public sealed class EmailAlertOptions
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 25;
    public bool EnableSsl { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string From { get; set; } = "cronforge@localhost";
    public string To { get; set; } = "ops@localhost";
    public string SubjectPrefix { get; set; } = "[CronForge]";
}
