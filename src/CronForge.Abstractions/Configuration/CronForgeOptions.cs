namespace CronForge.Abstractions.Configuration;

public class CronForgeOptions
{
    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(5);
    public string NodeId { get; set; } = $"{Environment.MachineName}-{Guid.NewGuid():N}";
    public int MaxConcurrentJobs { get; set; } = 10;
    public TimeSpan LockDuration { get; set; } = TimeSpan.FromMinutes(5);
    public TimeSpan LockRenewalInterval { get; set; } = TimeSpan.FromMinutes(1);
    public TimeSpan ShutdownTimeout { get; set; } = TimeSpan.FromSeconds(30);
    public TimeSpan ExecutionRetentionPeriod { get; set; } = TimeSpan.FromDays(30);
    public TimeSpan LogRetentionPeriod { get; set; } = TimeSpan.FromDays(30);
    public TimeSpan RetentionSweepInterval { get; set; } = TimeSpan.FromHours(6);
    public TimeSpan ProcessMetricsSamplingInterval { get; set; } = TimeSpan.FromSeconds(5);
    public string? PluginsPath { get; set; }
}
