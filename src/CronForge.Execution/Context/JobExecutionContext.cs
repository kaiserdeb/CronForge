using CronForge.Abstractions.Jobs;
using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Execution.Context;

public sealed class JobExecutionContext : IJobExecutionContext
{
    private readonly ILogStore _logStore;

    public ExecutionRecord Execution { get; }
    public JobDefinition JobDefinition { get; }
    public TriggerDefinition Trigger { get; }
    public IDictionary<string, object?> MergedData { get; }
    public CancellationToken CancellationToken { get; set; }

    public JobExecutionContext(
        ExecutionRecord execution,
        JobDefinition jobDefinition,
        TriggerDefinition trigger,
        ILogStore logStore,
        CancellationToken cancellationToken)
    {
        Execution = execution;
        JobDefinition = jobDefinition;
        Trigger = trigger;
        _logStore = logStore;
        CancellationToken = cancellationToken;
        MergedData = new Dictionary<string, object?>(jobDefinition.JobData);
    }

    public void Log(string message, ExecutionLogLevel level = ExecutionLogLevel.Information)
    {
        _ = LogAsync(message, level);
    }

    public async Task LogAsync(string message, ExecutionLogLevel level = ExecutionLogLevel.Information)
    {
        var log = new ExecutionLog
        {
            LogId = Guid.NewGuid().ToString("N"),
            ExecutionId = Execution.ExecutionId,
            Message = message,
            Level = level,
            Timestamp = DateTimeOffset.UtcNow
        };
        await _logStore.AppendLogAsync(log);
    }
}
