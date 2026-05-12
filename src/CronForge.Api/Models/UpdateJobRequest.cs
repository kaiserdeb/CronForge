namespace CronForge.Api.Models;

using CronForge.Abstractions.Models;

public sealed class UpdateJobRequest
{
    public string? JobName { get; set; }
    public string? MethodName { get; set; }
    public string? CronExpression { get; set; }
    public string? TimeZoneId { get; set; }
    public string? Description { get; set; }
    public MisfirePolicy? MisfirePolicy { get; set; }
    public bool? AllowConcurrent { get; set; }
    public string? QueueName { get; set; }
    public int? MaxRetryCount { get; set; }
    public double? RetryInitialDelaySeconds { get; set; }
    public double? TimeoutSeconds { get; set; }
    public bool? Enabled { get; set; }
}
