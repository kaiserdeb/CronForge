# CronForge.Example.MultiNode

Ejemplo para correr dos nodos contra la misma base PostgreSQL.

## Nodo 1

```bash
$env:CRONFORGE_NODE_ID='node-a'
$env:ASPNETCORE_URLS='http://localhost:5101'
dotnet run --project examples/CronForge.Example.MultiNode
```

## Nodo 2

```bash
$env:CRONFORGE_NODE_ID='node-b'
$env:ASPNETCORE_URLS='http://localhost:5102'
dotnet run --project examples/CronForge.Example.MultiNode
```

Luego abre ambos dashboards y observa que el job no concurrente se coordina entre nodos.
