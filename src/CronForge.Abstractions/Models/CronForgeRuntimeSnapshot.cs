namespace CronForge.Abstractions.Models;

public record CronForgeRuntimeSnapshot
{
    public required string NodeId { get; init; }
    public bool IsStarted { get; init; }
    public bool IsDraining { get; init; }
    public int RunningExecutionCount { get; init; }
    public DateTimeOffset? LastSchedulerPollAt { get; init; }
    public DateTimeOffset? LastQueueSweepAt { get; init; }
    public ProcessMetricsSnapshot? Process { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
}
