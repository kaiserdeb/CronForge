using CronForge.Api;
using CronForge.ExamplePlugin.Jobs;
using CronForge.Persistence.InMemory;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "CronForge Plugin Host";
});

builder.Services.AddCronForgeInMemoryQuickStart(forge =>
{
    forge.ConfigureOptions(options =>
    {
        options.NodeId = builder.Configuration["CronForge:NodeId"] ?? "plugin-host-node";
    });
    forge.UsePlugins(builder.Configuration["CronForge:PluginsPath"] ?? Path.Combine(AppContext.BaseDirectory, "plugins"));
    forge.AddJob(job => job.OfType<ReportJob>());
});

var app = builder.Build();

app.MapCronForgeApi();
app.MapGet("/", () => Results.Redirect("/api/cronforge/dashboard"));

await app.RunAsync();
