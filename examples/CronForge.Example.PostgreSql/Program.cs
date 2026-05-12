using CronForge.Abstractions.Jobs;
using CronForge.Api;
using CronForge.Persistence.PostgreSql;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCronForgePostgreSqlQuickStart(options =>
{
    options.ConnectionString = builder.Configuration.GetConnectionString("CronForge")
        ?? "Host=localhost;Port=5432;Database=cronforge;Username=postgres;Password=postgres";
    options.Schema = builder.Configuration["CronForge:Schema"] ?? "cronforge";
    options.UseDurableDispatch = true;
}, forge =>
{
    forge.ConfigureOptions(options =>
    {
        options.NodeId = builder.Configuration["CronForge:NodeId"] ?? "postgres-node-1";
    });

    forge.AddJob(job => job
        .WithIdentity("postgres-report", "PostgreSQL Report")
        .OfType<PostgreSqlReportJob>()
        .WithDescription("Demonstrates PostgreSQL-backed scheduling and logs.")
        .WithCronTrigger("*/20 * * * * *")
        .DisallowConcurrentExecution("postgres-reports")
        .WithRetry(2, TimeSpan.FromSeconds(2)));
});

var app = builder.Build();
app.MapCronForgeApi();
app.MapGet("/", () => Results.Redirect("/api/cronforge/dashboard"));
await app.RunAsync();

public sealed class PostgreSqlReportJob : IJob
{
    public async Task ExecuteAsync(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        await context.LogAsync("Starting PostgreSQL report job...");
        for (var i = 1; i <= 3; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await context.LogAsync($"Generating chunk {i}/3");
            await Task.Delay(400, cancellationToken);
        }

        await context.LogAsync("PostgreSQL report job completed.");
    }
}
