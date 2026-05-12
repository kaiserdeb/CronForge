namespace CronForge.Abstractions.Messaging;

public record JobMessage
{
    public string MessageId { get; init; } = Guid.NewGuid().ToString("N");
    public string? JobId { get; init; }
    public string? JobTypeName { get; init; }
    public string? MethodName { get; init; }
    public string? IdempotencyKey { get; init; }
    public Dictionary<string, object?> Data { get; init; } = new();
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}
