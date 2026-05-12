namespace CronForge.Abstractions.Models;

public record ExecutionRecord
{
    public required string ExecutionId { get; init; }
    public required string JobId { get; init; }
    public required string TriggerId { get; init; }
    public string? ExecutionKey { get; init; }
    public long FencingToken { get; init; }
    public ExecutionStatus Status { get; set; } = ExecutionStatus.Queued;
    public DateTimeOffset ScheduledFireTime { get; init; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? ErrorMessage { get; set; }
    public string? ErrorStackTrace { get; set; }
    public int RetryCount { get; set; }
    public string? NodeId { get; init; }
    public double? DurationMs { get; set; }
    public long? WorkingSetStartBytes { get; set; }
    public long? WorkingSetEndBytes { get; set; }
    public long? WorkingSetDeltaBytes { get; set; }
    public long? ManagedHeapStartBytes { get; set; }
    public long? ManagedHeapEndBytes { get; set; }
    public long? ManagedHeapDeltaBytes { get; set; }
}
