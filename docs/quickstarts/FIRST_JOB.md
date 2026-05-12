# First Job

Esta es la forma más rápida de ver CronForge funcionando.

## 1. Inicializa el workspace

```bash
dotnet run --project src/CronForge.Cli -- init . --provider inmemory
```

## 2. Levanta el host

Usa el snippet generado en `Program.cs.sample` o toma como base `examples/CronForge.Example`.

## 3. Compila el plugin de ejemplo

```bash
dotnet build examples/CronForge.ExamplePlugin
```

Luego copia `CronForge.ExamplePlugin.dll` a `./plugins`.

## 4. Arranca la app

Abre:

- `/api/cronforge/dashboard`
- `/api/cronforge/jobs`

## 5. Dispara un job manualmente

```bash
curl -X POST http://localhost:5000/api/cronforge/jobs/heartbeat/trigger
```

## 6. Observa el resultado

- Dashboard: `/api/cronforge/dashboard`
- Logs: `/api/cronforge/executions/{executionId}/logs`
