# Quickstart PostgreSQL

Ideal para producción con persistencia durable y colas recuperables.

## Host mínimo

```csharp
using CronForge.Api;
using CronForge.Persistence.PostgreSql;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCronForgePostgreSqlQuickStart(options =>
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
    "CronForge": "Host=localhost;Port=5432;Database=cronforge;Username=postgres;Password=postgres"
  }
}
```

## Migrar esquema

```bash
dotnet run --project src/CronForge.Cli -- migrate --provider postgres --connection "<connection>"
```

## CLI

```bash
dotnet run --project src/CronForge.Cli -- init . --provider postgres
```
