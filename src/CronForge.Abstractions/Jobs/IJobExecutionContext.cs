using CronForge.Abstractions.Models;

namespace CronForge.Abstractions.Jobs;

public interface IJobExecutionContext
{
    ExecutionRecord Execution { get; }
    JobDefinition JobDefinition { get; }
    TriggerDefinition Trigger { get; }
    IDictionary<string, object?> MergedData { get; }
    CancellationToken CancellationToken { get; }

    void Log(string message, ExecutionLogLevel level = ExecutionLogLevel.Information);
    Task LogAsync(string message, ExecutionLogLevel level = ExecutionLogLevel.Information);
}
