using CronForge.Abstractions.Jobs;
using CronForge.Api;
using CronForge.Persistence.InMemory;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCronForgeInMemoryQuickStart(forge =>
{
    forge.ConfigureOptions(options =>
    {
        options.NodeId = "dashboard-demo";
    });

    forge.AddJob(job => job
        .WithIdentity("dashboard-heartbeat", "Dashboard Heartbeat")
        .OfType<DashboardHeartbeatJob>()
        .WithCronTrigger("*/12 * * * * *"));

    forge.AddJob(job => job
        .WithIdentity("dashboard-report", "Dashboard Report")
        .OfType<DashboardReportJob>()
        .WithCronTrigger("*/18 * * * * *")
        .DisallowConcurrentExecution("dashboard-reports")
        .WithRetry(1, TimeSpan.FromSeconds(1)));
});

var app = builder.Build();
app.MapCronForgeApi();
app.MapGet("/", () => Results.Redirect("/api/cronforge/dashboard"));
await app.RunAsync();

public sealed class DashboardHeartbeatJob : IJob
{
    public async Task ExecuteAsync(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        await context.LogAsync($"Dashboard heartbeat at {DateTimeOffset.UtcNow:O}");
    }
}

public sealed class DashboardReportJob : IJob
{
    public async Task ExecuteAsync(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        await context.LogAsync("Dashboard report started.");
        await Task.Delay(6000, cancellationToken);
        await context.LogAsync("Dashboard report finished.");
    }
}
