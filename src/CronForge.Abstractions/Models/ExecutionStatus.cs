namespace CronForge.Abstractions.Models;

public enum ExecutionStatus
{
    Queued,
    Running,
    Completed,
    Failed,
    Cancelled,
    TimedOut
}
