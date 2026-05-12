namespace CronForge.Abstractions.Models;

public record JobDefinition
{
    public required string JobId { get; init; }
    public string? JobName { get; init; }
    public required string JobTypeAssemblyQualifiedName { get; init; }
    public string? Description { get; init; }
    public bool AllowConcurrent { get; init; } = true;
    public string? QueueName { get; init; }
    public int MaxRetryCount { get; init; }
    public TimeSpan? RetryInitialDelay { get; init; }
    public TimeSpan? Timeout { get; init; }
    public string? MethodName { get; init; }
    public Dictionary<string, object?> JobData { get; init; } = new();
    public bool Enabled { get; init; } = true;
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}
