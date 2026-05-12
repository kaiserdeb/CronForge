using CronForge.Abstractions.Jobs;
using CronForge.Api;
using CronForge.Persistence.SqlServer;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCronForgeSqlServerQuickStart(options =>
{
    options.ConnectionString = builder.Configuration.GetConnectionString("CronForge")
        ?? "Server=localhost;Database=CronForge;Trusted_Connection=True;TrustServerCertificate=True";
    options.Schema = builder.Configuration["CronForge:Schema"] ?? "cronforge";
    options.UseDurableDispatch = true;
}, forge =>
{
    forge.ConfigureOptions(options =>
    {
        options.NodeId = builder.Configuration["CronForge:NodeId"] ?? "sqlserver-node-1";
    });

    forge.AddJob(job => job
        .WithIdentity("sql-heartbeat", "SQL Heartbeat")
        .OfType<SqlHeartbeatJob>()
        .WithDescription("Simple heartbeat job backed by SQL Server persistence.")
        .WithCronTrigger("*/15 * * * * *")
        .DisallowConcurrentExecution("sql-heartbeats"));
});

var app = builder.Build();
app.MapCronForgeApi();
app.MapGet("/", () => Results.Redirect("/api/cronforge/dashboard"));
await app.RunAsync();

public sealed class SqlHeartbeatJob : IJob
{
    public async Task ExecuteAsync(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        await context.LogAsync($"SQL heartbeat from {context.Execution.NodeId} at {DateTimeOffset.UtcNow:O}");
        await Task.Delay(150, cancellationToken);
    }
}
