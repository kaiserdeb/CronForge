namespace CronForge.Abstractions.Models;

public record QueuedJob
{
    public required string QueuedJobId { get; init; }
    public required string JobId { get; init; }
    public required string TriggerId { get; init; }
    public string? QueueName { get; init; }
    public DateTimeOffset ScheduledFireTime { get; init; }
    public DateTimeOffset EnqueuedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset AvailableAt { get; init; } = DateTimeOffset.UtcNow;
    public int Priority { get; init; }
    public int AttemptCount { get; init; }
    public DateTimeOffset? DeadLetteredAt { get; init; }
    public string? DeadLetterReason { get; init; }
}
