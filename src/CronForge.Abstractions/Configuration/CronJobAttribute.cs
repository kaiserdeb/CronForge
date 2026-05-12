namespace CronForge.Abstractions.Configuration;

[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public sealed class CronJobAttribute : Attribute
{
    public string CronExpression { get; }
    public string? JobId { get; set; }
    public string? JobName { get; set; }
    public string? Description { get; set; }
    public bool AllowConcurrent { get; set; } = true;
    public string? QueueName { get; set; }
    public int MaxRetryCount { get; set; }
    public double RetryInitialDelaySeconds { get; set; } = 1;
    public double TimeoutSeconds { get; set; }
    public string? TimeZoneId { get; set; }
    public string? MethodName { get; set; }

    public CronJobAttribute(string cronExpression)
    {
        CronExpression = cronExpression;
    }
}
