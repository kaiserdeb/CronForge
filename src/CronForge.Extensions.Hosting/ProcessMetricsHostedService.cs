using System.Diagnostics;
using CronForge.Abstractions.Configuration;
using CronForge.Abstractions.Models;
using CronForge.Metrics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CronForge.Extensions.Hosting;

internal sealed class ProcessMetricsHostedService : BackgroundService
{
    private readonly ICronForgeMetrics _metrics;
    private readonly CronForgeOptions _options;

    public ProcessMetricsHostedService(ICronForgeMetrics metrics, IOptions<CronForgeOptions> options)
    {
        _metrics = metrics;
        _options = options.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var process = Process.GetCurrentProcess();
        var lastCpu = process.TotalProcessorTime;
        var lastSample = DateTimeOffset.UtcNow;

        while (!stoppingToken.IsCancellationRequested)
        {
            var interval = _options.ProcessMetricsSamplingInterval <= TimeSpan.Zero
                ? TimeSpan.FromSeconds(5)
                : _options.ProcessMetricsSamplingInterval;

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            process.Refresh();
            var now = DateTimeOffset.UtcNow;
            var currentCpu = process.TotalProcessorTime;
            var elapsedWallClock = now - lastSample;
            var elapsedCpu = currentCpu - lastCpu;

            var cpuUsage = elapsedWallClock.TotalMilliseconds <= 0
                ? 0
                : (elapsedCpu.TotalMilliseconds / (elapsedWallClock.TotalMilliseconds * Environment.ProcessorCount)) * 100d;

            var snapshot = new ProcessMetricsSnapshot
            {
                CpuUsagePercent = Math.Clamp(cpuUsage, 0d, 100d),
                WorkingSetBytes = process.WorkingSet64,
                PrivateMemoryBytes = process.PrivateMemorySize64,
                GcHeapBytes = GC.GetTotalMemory(false),
                ThreadCount = process.Threads.Count,
                SampledAt = now
            };

            _metrics.RecordProcessSnapshot(snapshot);
            lastCpu = currentCpu;
            lastSample = now;
        }
    }
}
