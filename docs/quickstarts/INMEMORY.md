# Quickstart InMemory

Ideal para empezar sin base de datos.

## Host mínimo

```csharp
using CronForge.Api;
using CronForge.Persistence.InMemory;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCronForgeInMemoryQuickStart(forge =>
{
    forge.UsePlugins("./plugins");
});

var app = builder.Build();
app.MapCronForgeApi();
await app.RunAsync();
```

## Siguiente paso

1. Compila `examples/CronForge.ExamplePlugin`.
2. Copia el DLL generado a `./plugins`.
3. Abre `/api/cronforge/dashboard`.
4. Ejecuta un job desde `/api/cronforge/jobs/{id}/trigger`.

## CLI

```bash
dotnet run --project src/CronForge.Cli -- init . --provider inmemory
```
