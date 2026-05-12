# Quickstart SQL Server

Ideal para un entorno persistente con dispatch durable.

## Host mínimo

```csharp
using CronForge.Api;
using CronForge.Persistence.SqlServer;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCronForgeSqlServerQuickStart(options =>
{
    options.ConnectionString = builder.Configuration.GetConnectionString("CronForge")!;
    options.Schema = "cronforge";
    options.UseDurableDispatch = true;
}, forge =>
{
    forge.UsePlugins("./plugins");
});

var app = builder.Build();
app.MapCronForgeApi();
await app.RunAsync();
```

## appsettings.json

```json
{
  "ConnectionStrings": {
    "CronForge": "Server=localhost;Database=CronForge;Trusted_Connection=True;TrustServerCertificate=True"
  }
}
```

## Migrar esquema

```bash
dotnet run --project src/CronForge.Cli -- migrate --provider sqlserver --connection "<connection>"
```

## CLI

```bash
dotnet run --project src/CronForge.Cli -- init . --provider sqlserver
```
