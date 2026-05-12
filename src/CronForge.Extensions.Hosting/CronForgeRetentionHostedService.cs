using CronForge.Abstractions.Configuration;
using CronForge.Persistence.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CronForge.Extensions.Hosting;

internal sealed class CronForgeRetentionHostedService : BackgroundService
{
    private readonly IExecutionStore _executionStore;
    private readonly ILogStore _logStore;
    private readonly CronForgeOptions _options;
    private readonly ILogger<CronForgeRetentionHostedService> _logger;

    public CronForgeRetentionHostedService(
        IExecutionStore executionStore,
        ILogStore logStore,
        IOptions<CronForgeOptions> options,
        ILogger<CronForgeRetentionHostedService> logger)
    {
        _executionStore = executionStore;
        _logStore = logStore;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunRetentionSweepAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Retention sweep failed");
            }

            var delay = _options.RetentionSweepInterval <= TimeSpan.Zero
                ? TimeSpan.FromHours(6)
                : _options.RetentionSweepInterval;

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task RunRetentionSweepAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var executionCutoff = now - _options.ExecutionRetentionPeriod;
        var logCutoff = now - _options.LogRetentionPeriod;

        var removedExecutions = await _executionStore.DeleteExecutionsCompletedBeforeAsync(executionCutoff, ct);
        var removedLogs = await _logStore.DeleteLogsOlderThanAsync(logCutoff, ct);

        if (removedExecutions > 0 || removedLogs > 0)
        {
            _logger.LogInformation(
                "Retention sweep removed {ExecutionCount} executions and {LogCount} logs",
                removedExecutions,
                removedLogs);
        }
    }
}
