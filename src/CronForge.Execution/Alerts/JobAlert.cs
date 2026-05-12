using CronForge.Abstractions.Models;

namespace CronForge.Execution.Alerts;

public sealed class JobAlert
{
    public required string JobId { get; init; }
    public required string ExecutionId { get; init; }
    public required ExecutionStatus Status { get; init; }
    public string? ErrorMessage { get; init; }
    public string? NodeId { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
}
