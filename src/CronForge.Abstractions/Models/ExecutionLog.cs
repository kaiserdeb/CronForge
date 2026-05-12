namespace CronForge.Abstractions.Models;

public record ExecutionLog
{
    public required string LogId { get; init; }
    public required string ExecutionId { get; init; }
    public required string Message { get; init; }
    public ExecutionLogLevel Level { get; init; } = ExecutionLogLevel.Information;
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
}
