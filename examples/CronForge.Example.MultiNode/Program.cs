using CronForge.Abstractions.Jobs;
using CronForge.Api;
using CronForge.Persistence.PostgreSql;

var builder = WebApplication.CreateBuilder(args);

var nodeId = Environment.GetEnvironmentVariable("CRONFORGE_NODE_ID")
    ?? builder.Configuration["CronForge:NodeId"]
    ?? $"multi-node-{Environment.ProcessId}";

var connectionString = Environment.GetEnvironmentVariable("CRONFORGE_CONNECTION")
    ?? builder.Configuration.GetConnectionString("CronForge")
    ?? "Host=localhost;Port=5432;Database=cronforge;Username=postgres;Password=postgres";

builder.Services.AddCronForgePostgreSqlQuickStart(options =>
{
    options.ConnectionString = connectionString;
    options.Schema = builder.Configuration["CronForge:Schema"] ?? "cronforge";
    options.UseDurableDispatch = true;
}, forge =>
{
    forge.ConfigureOptions(options =>
    {
        options.NodeId = nodeId;
        options.PollingInterval = TimeSpan.FromSeconds(3);
    });

    forge.AddJob(job => job
        .WithIdentity("shared-heartbeat", "Shared Heartbeat")
        .OfType<SharedHeartbeatJob>()
        .WithDescription("Use two processes against the same database to observe distributed coordination.")
        .WithCronTrigger("*/10 * * * * *")
        .DisallowConcurrentExecution("shared-heartbeat-queue"));
});

var app = builder.Build();
app.MapCronForgeApi();
app.MapGet("/", () => Results.Redirect("/api/cronforge/dashboard"));
await app.RunAsync();

public sealed class SharedHeartbeatJob : IJob
{
    public async Task ExecuteAsync(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        await context.LogAsync($"Shared heartbeat executing on {context.Execution.NodeId}");
        await Task.Delay(1_000, cancellationToken);
        await context.LogAsync($"Shared heartbeat finished on {context.Execution.NodeId}");
    }
}
