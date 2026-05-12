# CronForge.NET

**CronForge.NET** es un framework moderno y modular de scheduling distribuido para **.NET 8+**, que combina la potencia de Quartz.NET, la usabilidad de Hangfire y la arquitectura de pipeline de ASP.NET Core.
Soporta múltiples proveedores de persistencia (**InMemory**, **SQL Server**, **PostgreSQL**), ofrece una **API REST**, una **CLI** y un sistema extensible de **middleware**, observabilidad nativa con OpenTelemetry y ejecución segura en entornos multi-nodo.

---

## 🏗️ Arquitectura de Capas

CronForge.NET sigue principios de **Clean Architecture** y **modularidad estricta**: las abstracciones viven en su propia capa, el núcleo desconoce los detalles de persistencia, y los proveedores concretos se enchufan vía DI.

```mermaid
flowchart TB
    subgraph Integration["🔌 Integración"]
        HOST[CronForge.Extensions.Hosting]
        API[CronForge.Api]
        CLI[CronForge.Cli]
        METRICS[CronForge.Metrics]
    end

    subgraph Core["🧠 Núcleo"]
        CORE[CronForge.Core<br/>SchedulerEngine · TriggerEvaluator]
        EXEC[CronForge.Execution<br/>JobExecutor · MiddlewarePipeline]
    end

    subgraph Persistence["💾 Persistencia"]
        MEM[CronForge.Persistence.InMemory]
        SQL[CronForge.Persistence.SqlServer]
        PG[CronForge.Persistence.PostgreSql]
    end

    subgraph Abstractions["📐 Abstracciones"]
        ABS[CronForge.Abstractions]
        PABS[CronForge.Persistence.Abstractions]
        LABS[CronForge.DistributedLock.Abstractions]
    end

    subgraph Examples["📚 Ejemplos"]
        EX[CronForge.Example · Dashboard · MultiNode · WindowsService]
    end

    HOST --> CORE
    API --> CORE
    CLI --> CORE
    CORE --> EXEC
    EXEC --> PABS
    EXEC --> LABS
    CORE --> ABS
    MEM --> PABS
    SQL --> PABS
    PG --> PABS
    PABS --> ABS
    LABS --> ABS
    METRICS --> ABS
    Examples --> HOST
```

---

## 🔄 Flujo de Procesamiento de Jobs

### 1️⃣ Scheduling de Jobs (Cron)

Cuando se registra un job con expresión cron, el `SchedulerEngine` evalúa periódicamente los triggers, adquiere un lock distribuido y dispara la ejecución a través del pipeline.

```mermaid
sequenceDiagram
    participant User as 👤 Aplicación
    participant Sched as 📋 IScheduler
    participant TS as 💾 ITriggerStore
    participant Engine as 🧠 SchedulerEngine
    participant Lock as 🔒 IDistributedLockProvider
    participant Exec as ⚙️ JobExecutor
    participant Job as 🛠️ IJob

    User->>Sched: ScheduleJobAsync(jobDef)
    Sched->>TS: SaveTrigger(cron, nextFireTime)
    loop Cada PollingInterval (5s)
        Engine->>TS: GetDueTriggers()
        Engine->>Lock: AcquireAsync(jobId)
        Lock-->>Engine: ✅ lock token
        Engine->>Exec: ExecuteAsync(context)
        Exec->>Job: ExecuteAsync()
        Job-->>Exec: result
        Exec->>TS: UpdateNextFireTime()
    end
```

### 2️⃣ Dispatch On-Demand

Para ejecuciones inmediatas, `IJobDispatcher` encola un mensaje en `IJobMessageChannel`, que es consumido por `JobMessageConsumer` y ejecutado a través del mismo pipeline.

```mermaid
sequenceDiagram
    participant Caller as 👤 Caller
    participant Disp as 📨 IJobDispatcher
    participant Channel as 📬 IJobMessageChannel
    participant Consumer as 🔄 JobMessageConsumer
    participant Exec as ⚙️ JobExecutor
    participant Job as 🛠️ IJob

    Caller->>Disp: DispatchAsync(jobId)
    Disp->>Channel: Enqueue(message)
    Channel-->>Consumer: 📥 message
    Consumer->>Exec: ExecuteAsync(context)
    Exec->>Job: ExecuteAsync()
    Job-->>Exec: ✅ result
    Exec->>Channel: Ack()
```

### 3️⃣ Middleware Pipeline

Toda ejecución atraviesa una cadena de middlewares al estilo ASP.NET Core (logging, métricas, retry, timeout) antes de invocar al job.

```mermaid
sequenceDiagram
    participant Pipeline as 🚦 MiddlewarePipeline
    participant Log as 📝 LoggingMiddleware
    participant Met as 📊 MetricsMiddleware
    participant Retry as 🔁 RetryMiddleware
    participant Timeout as ⏱️ TimeoutMiddleware
    participant Job as 🛠️ IJob

    Pipeline->>Log: Invoke(ctx)
    Log->>Met: next()
    Met->>Retry: next()
    Retry->>Timeout: next()
    Timeout->>Job: ExecuteAsync()
    Job-->>Timeout: ✅
    Timeout-->>Retry: ✅
    Retry-->>Met: ✅ (record duration)
    Met-->>Log: ✅ (log result)
```

---

## 🎯 Estrategia de Persistencia (Strategy Pattern)

CronForge.NET utiliza **Strategy** para los proveedores de almacenamiento: las abstracciones (`IJobStore`, `ITriggerStore`, `IExecutionStore`, `ILogStore`, `IQueueStore`) tienen múltiples implementaciones intercambiables vía DI.

```mermaid
flowchart TB
    subgraph Client["🔌 Configuración DI"]
        DI[builder.Services.AddCronForge]
    end

    subgraph Strategy["📐 Abstracciones de Storage"]
        IJS[IJobStore]
        ITS[ITriggerStore]
        IES[IExecutionStore]
        ILS[ILogStore]
        IQS[IQueueStore]
    end

    subgraph Implementations["💾 Implementaciones"]
        MEM[🧪 InMemoryStores<br/>Dev / Tests]
        SQL[🗄️ SqlServerStores<br/>Producción]
        PG[🐘 PostgreSqlStores<br/>Producción]
    end

    DI -->|.AddInMemoryStores| MEM
    DI -->|.AddSqlServerStores| SQL
    DI -->|.AddPostgreSqlStores| PG

    MEM -.implementa.-> IJS
    MEM -.implementa.-> ITS
    SQL -.implementa.-> IJS
    SQL -.implementa.-> ITS
    SQL -.implementa.-> IES
    PG -.implementa.-> IJS
    PG -.implementa.-> ITS
    PG -.implementa.-> IES

    IJS --> Consumer[🧠 SchedulerEngine / JobExecutor]
    ITS --> Consumer
    IES --> Consumer
```

### Otros patrones aplicados

| Patrón | Implementación |
|---|---|
| **Middleware / Chain of Responsibility** | `IJobMiddleware` + `MiddlewarePipeline` |
| **Repository** | Stores (`IJobStore`, `IExecutionStore`, `ILogStore`) |
| **Factory** | `IJobActivator`, `IJobTypeResolver` |
| **Strategy** | Persistence providers + `IDistributedLockProvider` |
| **Observer** | Server-Sent Events (`CronForge.Api`) |
| **Dependency Injection** | Todo job y servicio se resuelve vía `IServiceProvider` |

---

## 🚀 Quickstart

### Instalación

```bash
dotnet add package CronForge.Extensions.Hosting
dotnet add package CronForge.Persistence.InMemory
```

### Registro en `Program.cs`

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCronForge(options =>
{
    options.NodeId = "node-1";
    options.PollingInterval = TimeSpan.FromSeconds(5);
})
.AddInMemoryStores();

var app = builder.Build();
app.Run();
```

### Definir un Job

```csharp
[CronJob("0/30 * * * * ?")] // cada 30 segundos
public class HeartbeatJob : IJob
{
    public async Task ExecuteAsync(IJobExecutionContext context, CancellationToken ct)
    {
        await context.LogAsync("💓 heartbeat");
    }
}
```

Más ejemplos paso a paso en:
- [docs/quickstarts/FIRST_JOB.md](docs/quickstarts/FIRST_JOB.md)
- [docs/quickstarts/INMEMORY.md](docs/quickstarts/INMEMORY.md)
- [docs/quickstarts/SQLSERVER.md](docs/quickstarts/SQLSERVER.md)
- [docs/quickstarts/POSTGRESQL.md](docs/quickstarts/POSTGRESQL.md)

---

## ⚙️ Configuración

### `appsettings.json` — SQL Server

```json
{
  "ConnectionStrings": {
    "CronForge": "Server=localhost;Database=CronForge;Trusted_Connection=True;TrustServerCertificate=True"
  },
  "CronForge": {
    "Schema": "cronforge",
    "NodeId": "sqlserver-node-1",
    "PollingInterval": "00:00:05"
  }
}
```

### `appsettings.json` — PostgreSQL

```json
{
  "ConnectionStrings": {
    "CronForge": "Host=localhost;Port=5432;Database=cronforge;Username=postgres;Password=postgres"
  },
  "CronForge": {
    "Schema": "cronforge",
    "NodeId": "postgres-node-1",
    "PollingInterval": "00:00:05"
  }
}
```

### Opciones principales (`CronForgeOptions`)

| Opción | Default | Descripción |
|---|---|---|
| `NodeId` | `Environment.MachineName` | Identificador único del nodo en cluster |
| `PollingInterval` | `5s` | Frecuencia con la que el scheduler evalúa triggers |
| `MaxConcurrentJobs` | `10` | Máximo de jobs ejecutándose en paralelo por nodo |
| `LockDuration` | `30s` | Duración del lock distribuido por ejecución |
| `ShutdownTimeout` | `30s` | Tiempo de gracia para drenar jobs al apagar |
| `Schema` | `cronforge` | Esquema SQL (SQL Server / PostgreSQL) |

> 💡 El esquema se **provisiona automáticamente** al iniciar para SQL Server y PostgreSQL.

---

## 📦 Proveedores Soportados

| Proveedor | Paquete | Caso de uso |
|---|---|---|
| 🧪 **InMemory** | `CronForge.Persistence.InMemory` | Desarrollo, tests, single-node |
| 🗄️ **SQL Server** | `CronForge.Persistence.SqlServer` | Producción, multi-node, entornos Microsoft |
| 🐘 **PostgreSQL** | `CronForge.Persistence.PostgreSql` | Producción, multi-node, cloud-native |

---

## 🔌 Extensibilidad

CronForge.NET está diseñado para extenderse sin tocar el núcleo:

- **Middleware personalizado** — implementar `IJobMiddleware` y registrarlo en el pipeline
- **Stores personalizados** — implementar `IJobStore`, `ITriggerStore`, `IExecutionStore`, etc.
- **Lock providers personalizados** — implementar `IDistributedLockProvider` (p. ej. Redis, ZooKeeper)
- **Plugins externos** — jobs cargados dinámicamente desde DLLs (ver `CronForge.Example.WindowsService.PluginHost`)
- **Type resolvers** — `IJobTypeResolver` para resolución custom de tipos de jobs

---

## 📊 Observabilidad

| Capacidad | Detalle |
|---|---|
| **Tracing** | `ActivitySource` nativo de OpenTelemetry en `CronForge.Metrics` |
| **Métricas** | `jobs_running`, `jobs_completed`, `jobs_failed`, `execution_duration`, `queue_length` |
| **Logs por ejecución** | Persistidos vía `ILogStore`, consultables por job/execution |
| **Dashboard real-time** | Server-Sent Events expuestos por `CronForge.Api` |
| **Health checks** | Endpoints listos para Kubernetes / Docker |

---

## 🛠️ CLI (`CronForge.Cli`)

```bash
cronforge init       # genera configuración base
cronforge doctor     # diagnostica conexión, esquema, locks
cronforge migrate    # provisiona/actualiza el esquema en la base de datos
```

---

## 📚 Ejemplos

Todos los ejemplos están bajo `examples/`:

| Ejemplo | Descripción |
|---|---|
| `CronForge.Example` | Host genérico cargando plugins |
| `CronForge.Example.Dashboard` | Dashboard operativo con InMemory |
| `CronForge.Example.MultiNode` | Dos nodos compartiendo PostgreSQL |
| `CronForge.Example.SqlServer` | Host con persistencia SQL Server |
| `CronForge.Example.PostgreSql` | Host con persistencia PostgreSQL |
| `CronForge.Example.WindowsService.PluginHost` | Windows Service con carga de plugins |

---

## 📝 Licencia

Copyright © 2026 — **CronForge.NET Contributors**.
Distribuido bajo licencia **MIT**.
