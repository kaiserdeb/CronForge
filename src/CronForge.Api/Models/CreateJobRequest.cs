namespace CronForge.Api.Models;

using CronForge.Abstractions.Models;

public sealed class CreateJobRequest
{
    public required string JobId { get; set; }
    public string? JobName { get; set; }
    public required string JobType { get; set; }
    public string? MethodName { get; set; }
    public required string CronExpression { get; set; }
    public string? TimeZoneId { get; set; }
    public string? Description { get; set; }
    public MisfirePolicy MisfirePolicy { get; set; } = MisfirePolicy.FireNow;
    public bool AllowConcurrent { get; set; } = true;
    public string? QueueName { get; set; }
    public int MaxRetryCount { get; set; }
    public double RetryInitialDelaySeconds { get; set; } = 1;
    public double TimeoutSeconds { get; set; }
    public Dictionary<string, object?>? Data { get; set; }
}
