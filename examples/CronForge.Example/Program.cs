using CronForge.Api;
using CronForge.Persistence.InMemory;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "CronForge";
});

builder.Services.AddCronForgeInMemoryQuickStart(forge => forge.UsePlugins("./plugins"));

var app = builder.Build();

app.MapCronForgeApi();

await app.RunAsync();
