namespace CronForge.Abstractions.Models;

public record TriggerDefinition
{
    public required string TriggerId { get; init; }
    public required string JobId { get; init; }
    public required string CronExpression { get; init; }
    public string? TimeZoneId { get; init; }
    public DateTimeOffset? StartAt { get; init; }
    public DateTimeOffset? EndAt { get; init; }
    public MisfirePolicy MisfirePolicy { get; init; } = MisfirePolicy.FireNow;
    public DateTimeOffset? NextFireTime { get; set; }
    public DateTimeOffset? LastFireTime { get; set; }
    public TriggerState State { get; set; } = TriggerState.Active;
}
