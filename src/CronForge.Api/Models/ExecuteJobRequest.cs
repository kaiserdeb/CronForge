namespace CronForge.Api.Models;

public sealed class ExecuteJobRequest
{
    public required string JobType { get; set; }
    public string? MethodName { get; set; }
    public Dictionary<string, object?>? Data { get; set; }
    public string? IdempotencyKey { get; set; }
}
