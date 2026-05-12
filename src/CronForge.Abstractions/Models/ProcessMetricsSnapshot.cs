namespace CronForge.Abstractions.Models;

public record ProcessMetricsSnapshot
{
    public double CpuUsagePercent { get; init; }
    public long WorkingSetBytes { get; init; }
    public long PrivateMemoryBytes { get; init; }
    public long GcHeapBytes { get; init; }
    public int ThreadCount { get; init; }
    public DateTimeOffset SampledAt { get; init; } = DateTimeOffset.UtcNow;
}
