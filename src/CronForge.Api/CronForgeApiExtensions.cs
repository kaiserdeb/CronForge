using CronForge.Abstractions.Messaging;
using CronForge.Abstractions.Models;
using CronForge.Abstractions.Scheduler;
using CronForge.Api.Models;
using CronForge.Persistence.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using System.Text.Json;

namespace CronForge.Api;

public static class CronForgeApiExtensions
{
    private static readonly JsonSerializerOptions DashboardJsonOptions = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapCronForgeApi(this IEndpointRouteBuilder app, string prefix = "/api/cronforge")
    {
        var group = app.MapGroup(prefix).WithTags("CronForge");

        // GET /api/cronforge/jobs
        group.MapGet("/jobs", async (IJobStore jobStore, CancellationToken ct) =>
        {
            var jobs = await jobStore.GetAllJobsAsync(ct);
            return Results.Ok(jobs);
        });

        // GET /api/cronforge/jobs/{id}
        group.MapGet("/jobs/{id}", async (string id, IJobStore jobStore, CancellationToken ct) =>
        {
            var job = await jobStore.GetJobAsync(id, ct);
            return job is not null ? Results.Ok(job) : Results.NotFound();
        });

        // POST /api/cronforge/jobs
        group.MapPost("/jobs", async (CreateJobRequest request, IScheduler scheduler, CancellationToken ct) =>
        {
            var jobId = await scheduler.ScheduleJobAsync(job =>
            {
                job.WithIdentity(request.JobId, request.JobName)
                   .OfType(Type.GetType(request.JobType)
                        ?? throw new InvalidOperationException($"Type '{request.JobType}' not found"))
                   .WithCronTrigger(request.CronExpression, request.TimeZoneId, trigger =>
                       trigger.WithMisfirePolicy(request.MisfirePolicy));

                if (!string.IsNullOrEmpty(request.Description))
                    job.WithDescription(request.Description);

                if (!string.IsNullOrEmpty(request.MethodName))
                    job.WithMethod(request.MethodName);

                if (!request.AllowConcurrent)
                    job.DisallowConcurrentExecution(request.QueueName);

                if (request.MaxRetryCount > 0)
                    job.WithRetry(request.MaxRetryCount, TimeSpan.FromSeconds(request.RetryInitialDelaySeconds));

                if (request.TimeoutSeconds > 0)
                    job.WithTimeout(TimeSpan.FromSeconds(request.TimeoutSeconds));

                if (request.Data is not null)
                {
                    foreach (var (key, value) in request.Data)
                        job.WithData(key, value);
                }
            }, ct);

            return Results.Created($"{prefix}/jobs/{jobId}", new { jobId });
        });

        // PUT /api/cronforge/jobs/{id}
        group.MapPut("/jobs/{id}", async (string id, UpdateJobRequest request, IJobStore jobStore, ITriggerStore triggerStore, CancellationToken ct) =>
        {
            var existing = await jobStore.GetJobAsync(id, ct);
            if (existing is null) return Results.NotFound();

            var updated = existing with
            {
                JobName = request.JobName ?? existing.JobName,
                MethodName = request.MethodName ?? existing.MethodName,
                Description = request.Description ?? existing.Description,
                AllowConcurrent = request.AllowConcurrent ?? existing.AllowConcurrent,
                QueueName = request.QueueName ?? existing.QueueName,
                MaxRetryCount = request.MaxRetryCount ?? existing.MaxRetryCount,
                RetryInitialDelay = request.RetryInitialDelaySeconds.HasValue
                    ? TimeSpan.FromSeconds(request.RetryInitialDelaySeconds.Value)
                    : existing.RetryInitialDelay,
                Timeout = request.TimeoutSeconds.HasValue
                    ? TimeSpan.FromSeconds(request.TimeoutSeconds.Value)
                    : existing.Timeout,
                Enabled = request.Enabled ?? existing.Enabled
            };

            await jobStore.SaveJobAsync(updated, ct);

            // Update trigger cron if provided
            if (!string.IsNullOrEmpty(request.CronExpression))
            {
                var triggers = await triggerStore.GetTriggersForJobAsync(id, ct);
                foreach (var trigger in triggers)
                {
                    var updatedTrigger = trigger with
                    {
                        CronExpression = request.CronExpression,
                        TimeZoneId = request.TimeZoneId ?? trigger.TimeZoneId,
                        MisfirePolicy = request.MisfirePolicy ?? trigger.MisfirePolicy
                    };
                    await triggerStore.SaveTriggerAsync(updatedTrigger, ct);
                }
            }
            else if (request.MisfirePolicy.HasValue)
            {
                var triggers = await triggerStore.GetTriggersForJobAsync(id, ct);
                foreach (var trigger in triggers)
                {
                    var updatedTrigger = trigger with
                    {
                        MisfirePolicy = request.MisfirePolicy.Value
                    };
                    await triggerStore.SaveTriggerAsync(updatedTrigger, ct);
                }
            }

            return Results.Ok(updated);
        });

        // DELETE /api/cronforge/jobs/{id}
        group.MapDelete("/jobs/{id}", async (string id, IScheduler scheduler, CancellationToken ct) =>
        {
            await scheduler.DeleteJobAsync(id, ct);
            return Results.NoContent();
        });

        // POST /api/cronforge/jobs/{id}/pause
        group.MapPost("/jobs/{id}/pause", async (string id, IScheduler scheduler, CancellationToken ct) =>
        {
            await scheduler.PauseJobAsync(id, ct);
            return Results.Ok(new { status = "paused", jobId = id });
        });

        // POST /api/cronforge/jobs/{id}/resume
        group.MapPost("/jobs/{id}/resume", async (string id, IScheduler scheduler, CancellationToken ct) =>
        {
            await scheduler.ResumeJobAsync(id, ct);
            return Results.Ok(new { status = "resumed", jobId = id });
        });

        group.MapPost("/jobs/{id}/disable", async (string id, IJobStore jobStore, CancellationToken ct) =>
        {
            var job = await jobStore.GetJobAsync(id, ct);
            if (job is null)
                return Results.NotFound();

            await jobStore.SaveJobAsync(job with { Enabled = false }, ct);
            return Results.Ok(new { status = "disabled", jobId = id });
        });

        group.MapPost("/jobs/{id}/enable", async (string id, IJobStore jobStore, CancellationToken ct) =>
        {
            var job = await jobStore.GetJobAsync(id, ct);
            if (job is null)
                return Results.NotFound();

            await jobStore.SaveJobAsync(job with { Enabled = true }, ct);
            return Results.Ok(new { status = "enabled", jobId = id });
        });

        // POST /api/cronforge/jobs/{id}/trigger — execute registered job now
        group.MapPost("/jobs/{id}/trigger", async (string id, IJobDispatcher dispatcher, CancellationToken ct) =>
        {
            var messageId = await dispatcher.DispatchAsync(id, ct: ct);
            return Results.Accepted(value: new { messageId, jobId = id, status = "dispatched" });
        });

        // POST /api/cronforge/execute — ad-hoc one-time execution
        group.MapPost("/execute", async (ExecuteJobRequest request, IJobDispatcher dispatcher, CancellationToken ct) =>
        {
            var messageId = await dispatcher.DispatchAsync(
                request.JobType, request.MethodName, request.Data, request.IdempotencyKey, ct);
            return Results.Accepted(value: new { messageId, jobType = request.JobType, status = "dispatched" });
        });

        // GET /api/cronforge/jobs/{id}/executions
        group.MapGet("/jobs/{id}/executions", async (string id, IExecutionStore executionStore, CancellationToken ct) =>
        {
            var executions = await executionStore.GetRunningExecutionsForJobAsync(id, ct);
            return Results.Ok(executions);
        });

        // GET /api/cronforge/executions/{id}/logs
        group.MapGet("/executions/{id}/logs", async (string id, ILogStore logStore, CancellationToken ct) =>
        {
            var logs = await logStore.GetLogsForExecutionAsync(id, ct);
            return Results.Ok(logs);
        });

        group.MapPost("/executions/{id}/cancel", async (string id, ICronForgeRuntime runtime, CancellationToken ct) =>
        {
            var cancelled = await runtime.CancelExecutionAsync(id, ct);
            return cancelled
                ? Results.Accepted(value: new { status = "cancelling", executionId = id })
                : Results.NotFound(new { status = "not-found", executionId = id });
        });

        group.MapGet("/executions/{id}/logs/stream", async (
            string id,
            HttpContext httpContext,
            ILogStore logStore,
            CancellationToken ct) =>
        {
            httpContext.Response.Headers.CacheControl = "no-cache";
            httpContext.Response.Headers.Connection = "keep-alive";
            httpContext.Response.Headers.Append("X-Accel-Buffering", "no");
            httpContext.Response.ContentType = "text/event-stream";

            while (!ct.IsCancellationRequested)
            {
                var logs = await logStore.GetLogsForExecutionAsync(id, ct);
                var payload = JsonSerializer.Serialize(
                    logs.Select(log => new
                    {
                        log.LogId,
                        log.ExecutionId,
                        level = log.Level.ToString(),
                        log.Message,
                        log.Timestamp
                    }),
                    DashboardJsonOptions);

                await httpContext.Response.WriteAsync("event: logs\n", ct);
                await httpContext.Response.WriteAsync($"data: {payload}\n\n", ct);
                await httpContext.Response.Body.FlushAsync(ct);

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
            }
        });

        // GET /api/cronforge/dashboard/summary
        group.MapGet("/dashboard/summary", async (
            IJobStore jobStore,
            IExecutionStore executionStore,
            IQueueStore queueStore,
            ICronForgeRuntime runtime,
            CancellationToken ct) =>
        {
            var summary = await BuildDashboardSummaryAsync(jobStore, executionStore, queueStore, runtime, ct);
            return Results.Ok(summary);
        });

        group.MapGet("/dashboard/stream", async (
            HttpContext httpContext,
            IJobStore jobStore,
            IExecutionStore executionStore,
            IQueueStore queueStore,
            ICronForgeRuntime runtime,
            CancellationToken ct) =>
        {
            httpContext.Response.Headers.CacheControl = "no-cache";
            httpContext.Response.Headers.Connection = "keep-alive";
            httpContext.Response.Headers.Append("X-Accel-Buffering", "no");
            httpContext.Response.ContentType = "text/event-stream";

            while (!ct.IsCancellationRequested)
            {
                var summary = await BuildDashboardSummaryAsync(jobStore, executionStore, queueStore, runtime, ct);
                var payload = JsonSerializer.Serialize(summary, DashboardJsonOptions);

                await httpContext.Response.WriteAsync("event: summary\n", ct);
                await httpContext.Response.WriteAsync($"data: {payload}\n\n", ct);
                await httpContext.Response.Body.FlushAsync(ct);

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
            }
        });

        // GET /api/cronforge/dashboard/recent
        group.MapGet("/dashboard/recent", async (int? take, IExecutionStore executionStore, CancellationToken ct) =>
        {
            var limit = Math.Clamp(take ?? 50, 1, 500);
            var recent = await executionStore.GetRecentExecutionsAsync(limit, ct);
            return Results.Ok(recent);
        });

        group.MapGet("/dashboard/queues", async (IJobStore jobStore, IQueueStore queueStore, CancellationToken ct) =>
        {
            var jobs = await jobStore.GetAllJobsAsync(ct);
            var queueSummaries = new List<object>();
            foreach (var job in jobs.Where(j => !j.AllowConcurrent))
            {
                var queueName = job.QueueName ?? job.JobId;
                queueSummaries.Add(new
                {
                    jobId = job.JobId,
                    queueName,
                    queued = await queueStore.GetQueueLengthAsync(queueName, ct),
                    deadLettered = await queueStore.GetDeadLetterLengthAsync(queueName, ct)
                });
            }

            return Results.Ok(new
            {
                timestamp = DateTimeOffset.UtcNow,
                queues = queueSummaries
            });
        });

        group.MapGet("/dashboard/deadletters", async (string? queueName, int? take, IQueueStore queueStore, CancellationToken ct) =>
        {
            var limit = Math.Clamp(take ?? 50, 1, 500);
            var deadLetters = await queueStore.GetDeadLettersAsync(queueName, limit, ct);
            return Results.Ok(new
            {
                timestamp = DateTimeOffset.UtcNow,
                deadLetters
            });
        });

        group.MapPost("/deadletters/{id}/requeue", async (string id, IQueueStore queueStore, CancellationToken ct) =>
        {
            var requeued = await queueStore.RequeueDeadLetterAsync(id, ct);
            return requeued
                ? Results.Accepted(value: new { status = "requeued", queuedJobId = id })
                : Results.NotFound(new { status = "not-found", queuedJobId = id });
        });

        group.MapGet("/operations/state", async (ICronForgeRuntime runtime, CancellationToken ct) =>
        {
            var snapshot = await runtime.GetSnapshotAsync(ct);
            return Results.Ok(snapshot);
        });

        group.MapPost("/operations/drain", async (ICronForgeRuntime runtime, CancellationToken ct) =>
        {
            await runtime.DrainAsync(ct);
            return Results.Accepted(value: new { status = "draining" });
        });

        group.MapPost("/operations/resume", async (ICronForgeRuntime runtime, CancellationToken ct) =>
        {
            await runtime.ResumeAsync(ct);
            return Results.Accepted(value: new { status = "running" });
        });

        group.MapGet("/health", async (ICronForgeRuntime runtime, CancellationToken ct) => Results.Ok(new
        {
            status = "ok",
            runtime = await runtime.GetSnapshotAsync(ct),
            timestamp = DateTimeOffset.UtcNow
        }));

        group.MapGet("/health/ready", async (ICronForgeRuntime runtime, CancellationToken ct) =>
        {
            var snapshot = await runtime.GetSnapshotAsync(ct);
            var ready = snapshot.IsStarted && !snapshot.IsDraining;
            return ready
                ? Results.Ok(new { status = "ready", snapshot.Timestamp, runtime = snapshot })
                : Results.Json(
                    new { status = "not-ready", snapshot.Timestamp, runtime = snapshot },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
        });

        // GET /api/cronforge/dashboard (simple operational UI)
        group.MapGet("/dashboard", () =>
        {
            const string html = """
<!doctype html>
<html lang="en">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1" />
  <title>CronForge Dashboard</title>
  <style>
    @import url('https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600;700;800&display=swap');
    :root {
      --bg:#0f1117;
      --bg-elevated:#1a1d27;
      --bg-card:#1e2130;
      --bg-card-hover:#242840;
      --ink:#e8eaf0;
      --ink-secondary:#9ba1b7;
      --ink-muted:#636a83;
      --border:rgba(148,163,210,.1);
      --border-hover:rgba(148,163,210,.2);
      --accent:#6366f1;
      --accent-glow:rgba(99,102,241,.15);
      --accent-hover:#818cf8;
      --ok:#10b981;
      --ok-bg:rgba(16,185,129,.1);
      --warn:#f59e0b;
      --warn-bg:rgba(245,158,11,.1);
      --bad:#ef4444;
      --bad-bg:rgba(239,68,68,.1);
      --run:#3b82f6;
      --run-bg:rgba(59,130,246,.1);
      --radius:12px;
      --radius-lg:16px;
      --shadow:0 4px 24px rgba(0,0,0,.25);
      --transition:all .2s cubic-bezier(.4,0,.2,1);
    }
    @keyframes pulse { 0%,100%{opacity:1} 50%{opacity:.5} }
    @keyframes fadeIn { from{opacity:0;transform:translateY(8px)} to{opacity:1;transform:translateY(0)} }
    @keyframes slideIn { from{opacity:0;transform:translateX(-12px)} to{opacity:1;transform:translateX(0)} }
    * { box-sizing:border-box; margin:0; padding:0; }
    body {
      font-family:'Inter',system-ui,-apple-system,sans-serif;
      color:var(--ink);
      background:var(--bg);
      min-height:100vh;
      -webkit-font-smoothing:antialiased;
    }
    .wrap { max-width:1400px; margin:0 auto; padding:24px 24px 48px; }
    .topbar {
      display:flex;
      justify-content:space-between;
      align-items:center;
      gap:16px;
      padding:16px 0 28px;
      border-bottom:1px solid var(--border);
      margin-bottom:24px;
      flex-wrap:wrap;
    }
    .brand {
      display:flex;
      align-items:center;
      gap:12px;
    }
    .logo {
      width:36px;
      height:36px;
      background:linear-gradient(135deg,var(--accent),#a78bfa);
      border-radius:10px;
      display:flex;
      align-items:center;
      justify-content:center;
      font-weight:800;
      font-size:16px;
      color:#fff;
      box-shadow:0 0 20px var(--accent-glow);
    }
    .brand h1 {
      font-size:20px;
      font-weight:700;
      letter-spacing:-.02em;
      background:linear-gradient(135deg,#e8eaf0,#9ba1b7);
      -webkit-background-clip:text;
      -webkit-text-fill-color:transparent;
    }
    .brand-sub {
      color:var(--ink-muted);
      font-size:12px;
      margin-top:2px;
    }
    .controls {
      display:flex;
      gap:10px;
      align-items:center;
      flex-wrap:wrap;
    }
    .live-badge {
      display:inline-flex;
      align-items:center;
      gap:8px;
      background:var(--bg-card);
      border:1px solid var(--border);
      border-radius:999px;
      padding:8px 14px;
      font-size:12px;
      font-weight:500;
      color:var(--ink-secondary);
    }
    .dot {
      width:8px;
      height:8px;
      border-radius:50%;
      background:var(--warn);
      flex-shrink:0;
    }
    .dot.live { background:var(--ok); animation:pulse 2s ease-in-out infinite; }
    .dot.off { background:var(--bad); }
    .btn {
      border:none;
      border-radius:8px;
      padding:8px 16px;
      font-size:12px;
      font-weight:600;
      letter-spacing:.02em;
      cursor:pointer;
      transition:var(--transition);
      font-family:inherit;
    }
    .btn-primary {
      background:var(--accent);
      color:#fff;
    }
    .btn-primary:hover { background:var(--accent-hover); transform:translateY(-1px); box-shadow:0 4px 12px var(--accent-glow); }
    .btn-ghost {
      background:var(--bg-card);
      color:var(--ink-secondary);
      border:1px solid var(--border);
    }
    .btn-ghost:hover { border-color:var(--border-hover); color:var(--ink); background:var(--bg-card-hover); }
    .btn-sm { padding:6px 12px; font-size:11px; border-radius:6px; }
    .btn-danger { background:var(--bad-bg); color:var(--bad); border:1px solid rgba(239,68,68,.2); }
    .btn-danger:hover { background:rgba(239,68,68,.2); }
    .grid {
      display:grid;
      grid-template-columns:repeat(auto-fit,minmax(175px,1fr));
      gap:12px;
      margin-bottom:24px;
    }
    .card {
      background:var(--bg-card);
      border:1px solid var(--border);
      border-radius:var(--radius);
      padding:20px;
      transition:var(--transition);
      position:relative;
      overflow:hidden;
    }
    .card::before {
      content:'';
      position:absolute;
      top:0; left:0; right:0;
      height:2px;
      background:linear-gradient(90deg,transparent,var(--accent),transparent);
      opacity:0;
      transition:opacity .3s;
    }
    .card:hover { border-color:var(--border-hover); }
    .card:hover::before { opacity:1; }
    .card-label {
      color:var(--ink-muted);
      font-size:11px;
      font-weight:600;
      text-transform:uppercase;
      letter-spacing:.08em;
    }
    .card-value {
      margin-top:8px;
      font-size:28px;
      line-height:1;
      font-weight:800;
      letter-spacing:-.03em;
      font-variant-numeric:tabular-nums;
    }
    .card-hint {
      margin-top:8px;
      color:var(--ink-muted);
      font-size:11px;
    }
    .card-value.ok { color:var(--ok); }
    .card-value.warn { color:var(--warn); }
    .card-value.bad { color:var(--bad); }
    .card-value.run { color:var(--run); }
    .layout {
      display:grid;
      grid-template-columns:1fr 380px;
      gap:16px;
    }
    .panel {
      background:var(--bg-card);
      border:1px solid var(--border);
      border-radius:var(--radius-lg);
      overflow:hidden;
    }
    .panel-header {
      display:flex;
      justify-content:space-between;
      align-items:center;
      padding:16px 20px;
      border-bottom:1px solid var(--border);
    }
    .panel-title {
      font-size:14px;
      font-weight:600;
      color:var(--ink);
      display:flex;
      align-items:center;
      gap:8px;
    }
    .panel-title .icon {
      width:18px;
      height:18px;
      border-radius:5px;
      display:inline-flex;
      align-items:center;
      justify-content:center;
      font-size:10px;
    }
    .panel-body { padding:0; }
    .panel-padded { padding:16px 20px; }
    table { width:100%; border-collapse:collapse; }
    thead { position:sticky; top:0; z-index:1; }
    th {
      text-align:left;
      padding:10px 16px;
      font-size:11px;
      font-weight:600;
      text-transform:uppercase;
      letter-spacing:.06em;
      color:var(--ink-muted);
      background:var(--bg-elevated);
      border-bottom:1px solid var(--border);
      white-space:nowrap;
    }
    td {
      padding:12px 16px;
      font-size:13px;
      border-bottom:1px solid var(--border);
      vertical-align:middle;
      color:var(--ink-secondary);
    }
    tr { transition:background .15s; }
    tr:hover { background:var(--bg-card-hover); }
    tr[data-clickable] { cursor:pointer; }
    .exec-id {
      font-family:'SF Mono',Consolas,'Liberation Mono',monospace;
      font-size:11px;
      color:var(--ink-muted);
      max-width:100px;
      overflow:hidden;
      text-overflow:ellipsis;
      white-space:nowrap;
    }
    .job-name { font-weight:600; color:var(--ink); font-size:13px; }
    .job-id { font-size:11px; color:var(--ink-muted); margin-top:2px; }
    .badge {
      display:inline-flex;
      align-items:center;
      gap:5px;
      border-radius:6px;
      padding:4px 10px;
      font-size:11px;
      font-weight:600;
      white-space:nowrap;
    }
    .badge::before {
      content:'';
      width:6px;
      height:6px;
      border-radius:50%;
    }
    .badge-Completed { background:var(--ok-bg); color:var(--ok); }
    .badge-Completed::before { background:var(--ok); }
    .badge-Failed,.badge-TimedOut { background:var(--bad-bg); color:var(--bad); }
    .badge-Failed::before,.badge-TimedOut::before { background:var(--bad); }
    .badge-Running { background:var(--run-bg); color:var(--run); }
    .badge-Running::before { background:var(--run); animation:pulse 1.5s ease-in-out infinite; }
    .badge-Queued { background:var(--warn-bg); color:var(--warn); }
    .badge-Queued::before { background:var(--warn); }
    .section { padding:16px 20px; border-bottom:1px solid var(--border); }
    .section:last-child { border-bottom:none; }
    .section-title {
      font-size:12px;
      font-weight:600;
      text-transform:uppercase;
      letter-spacing:.06em;
      color:var(--ink-muted);
      margin-bottom:12px;
    }
    .list-item {
      display:flex;
      justify-content:space-between;
      align-items:center;
      gap:12px;
      padding:10px 0;
      border-bottom:1px solid var(--border);
    }
    .list-item.new-item { animation:fadeIn .3s ease both; }
    .list-item:last-child { border-bottom:none; }
    .list-label { font-size:13px; font-weight:500; color:var(--ink); }
    .list-sub { font-size:11px; color:var(--ink-muted); margin-top:3px; }
    .list-actions { display:flex; gap:6px; flex-shrink:0; }
    .tag {
      display:inline-flex;
      align-items:center;
      padding:3px 8px;
      border-radius:6px;
      font-size:11px;
      font-weight:500;
      background:var(--bg-elevated);
      color:var(--ink-secondary);
      border:1px solid var(--border);
    }
    .tag-ok { background:var(--ok-bg); color:var(--ok); border-color:rgba(16,185,129,.2); }
    .tag-bad { background:var(--bad-bg); color:var(--bad); border-color:rgba(239,68,68,.2); }
    .node-dot {
      width:10px;
      height:10px;
      border-radius:50%;
      flex-shrink:0;
    }
    .log-entry {
      padding:10px 14px;
      background:var(--bg-elevated);
      border-radius:8px;
      border:1px solid var(--border);
    }
    .log-entry.new-item { animation:slideIn .3s ease both; }
    .log-header {
      display:flex;
      justify-content:space-between;
      align-items:center;
      margin-bottom:4px;
    }
    .log-level {
      font-size:10px;
      font-weight:700;
      text-transform:uppercase;
      letter-spacing:.08em;
    }
    .log-level-Information { color:var(--run); }
    .log-level-Warning { color:var(--warn); }
    .log-level-Error { color:var(--bad); }
    .log-level-Debug { color:var(--ink-muted); }
    .log-time { font-size:10px; color:var(--ink-muted); font-family:'SF Mono',Consolas,monospace; }
    .log-msg { font-size:12px; line-height:1.5; color:var(--ink-secondary); }
    .empty-state {
      padding:32px 20px;
      text-align:center;
      color:var(--ink-muted);
      font-size:13px;
    }
    .table-scroll { max-height:420px; overflow-y:auto; }
    .table-scroll::-webkit-scrollbar { width:6px; }
    .table-scroll::-webkit-scrollbar-track { background:transparent; }
    .table-scroll::-webkit-scrollbar-thumb { background:var(--border); border-radius:3px; }
    .logs-scroll { max-height:340px; overflow-y:auto; display:grid; gap:6px; padding:0 20px 16px; }
    .logs-scroll::-webkit-scrollbar { width:6px; }
    .logs-scroll::-webkit-scrollbar-track { background:transparent; }
    .logs-scroll::-webkit-scrollbar-thumb { background:var(--border); border-radius:3px; }
    .stack-gap { display:grid; gap:16px; }
    .error-cell {
      max-width:160px;
      overflow:hidden;
      text-overflow:ellipsis;
      white-space:nowrap;
      color:var(--bad);
      font-size:12px;
    }
    @media (max-width:1024px) {
      .layout { grid-template-columns:1fr; }
    }
    @media (max-width:640px) {
      .topbar { flex-direction:column; align-items:flex-start; }
      .grid { grid-template-columns:repeat(2,1fr); }
    }
  </style>
</head>
<body>
  <div class="wrap">
    <div class="topbar">
      <div class="brand">
        <div class="logo">CF</div>
        <div>
          <h1>CronForge</h1>
          <div class="brand-sub" id="ts">Connecting to live dashboard...</div>
        </div>
      </div>
      <div class="controls">
        <div class="live-badge">
          <span class="dot" id="liveDot"></span>
          <span id="liveState">Connecting</span>
        </div>
        <button class="btn btn-ghost btn-sm" id="resumeBtn">Resume Node</button>
        <button class="btn btn-danger btn-sm" id="drainBtn">Drain Node</button>
      </div>
    </div>
    <div class="grid">
      <div class="card"><div class="card-label">Total Jobs</div><div class="card-value" id="totalJobs">-</div><div class="card-hint">Loaded definitions</div></div>
      <div class="card"><div class="card-label">Enabled</div><div class="card-value ok" id="enabledJobs">-</div><div class="card-hint">Active jobs</div></div>
      <div class="card"><div class="card-label">Running</div><div class="card-value run" id="runningJobs">-</div><div class="card-hint">Executing now</div></div>
      <div class="card"><div class="card-label">Queued</div><div class="card-value warn" id="queuedJobs">-</div><div class="card-hint">Awaiting turn</div></div>
      <div class="card"><div class="card-label">Failures</div><div class="card-value bad" id="failedRecent">-</div><div class="card-hint">Last 20 executions</div></div>
      <div class="card"><div class="card-label">Dead Letters</div><div class="card-value" id="deadLetterJobs">-</div><div class="card-hint">Quarantined</div></div>
      <div class="card"><div class="card-label">CPU</div><div class="card-value" id="cpuUsage">-</div><div class="card-hint">Process usage</div></div>
      <div class="card"><div class="card-label">Working Set</div><div class="card-value" id="workingSetMb">-</div><div class="card-hint">Resident memory</div></div>
      <div class="card"><div class="card-label">GC Heap</div><div class="card-value" id="gcHeapMb">-</div><div class="card-hint">Managed heap</div></div>
      <div class="card"><div class="card-label">Node Mode</div><div class="card-value" id="nodeMode">-</div><div class="card-hint" id="nodeId">-</div></div>
    </div>
    <div class="layout">
      <div class="stack-gap">
        <div class="panel">
          <div class="panel-header">
            <div class="panel-title"><span class="icon" style="background:var(--run-bg);color:var(--run);">N</span> Nodes</div>
          </div>
          <div class="panel-body panel-padded" id="nodeGroups">
            <div class="empty-state">Waiting for data...</div>
          </div>
        </div>
        <div class="panel">
          <div class="panel-header">
            <div class="panel-title"><span class="icon" style="background:var(--accent-glow);color:var(--accent);">E</span> Recent Executions</div>
          </div>
          <div class="panel-body table-scroll">
            <table>
              <thead><tr><th>Execution</th><th>Job</th><th>Queue</th><th>Status</th><th>Duration</th><th>Memory</th><th>Node</th><th>Error</th><th>Action</th></tr></thead>
              <tbody id="rows"></tbody>
            </table>
          </div>
        </div>
      </div>
      <div class="panel">
        <div class="section">
          <div class="section-title">Jobs</div>
          <div id="jobs"><div class="empty-state">Waiting for data...</div></div>
        </div>
        <div class="section">
          <div class="section-title">Queues</div>
          <div id="queues"><div class="empty-state">No queues</div></div>
        </div>
        <div class="section">
          <div class="section-title">Dead Letters</div>
          <div id="deadLetters"><div class="empty-state">No dead letters</div></div>
        </div>
        <div class="section">
          <div class="section-title">Execution Logs</div>
          <div class="list-sub" id="logMeta" style="margin-bottom:10px;">Click an execution row to stream logs in real time.</div>
        </div>
        <div class="logs-scroll" id="logs"></div>
      </div>
    </div>
  </div>
  <script>
    let summarySource = null;
    let logsSource = null;
    let selectedExecutionId = null;

    function setLiveState(label, cls) {
      document.getElementById('liveState').textContent = label;
      const dot = document.getElementById('liveDot');
      dot.className = 'dot ' + cls;
    }

    async function sendAction(payload) {
      try {
        if (payload?.type !== 'action') return;

        let response;
        switch ((payload.action ?? '').toLowerCase()) {
          case 'drain':
            response = await fetch(window.location.pathname.replace(/\/dashboard$/, '/operations/drain'), { method: 'POST' });
            break;
          case 'resume':
            response = await fetch(window.location.pathname.replace(/\/dashboard$/, '/operations/resume'), { method: 'POST' });
            break;
          case 'trigger':
            response = await fetch(window.location.pathname.replace(/\/dashboard$/, '/jobs/' + encodeURIComponent(payload.jobId) + '/trigger'), { method: 'POST' });
            break;
          case 'enable':
          case 'disable':
            response = await fetch(window.location.pathname.replace(/\/dashboard$/, '/jobs/' + encodeURIComponent(payload.jobId) + '/' + payload.action.toLowerCase()), { method: 'POST' });
            break;
          case 'cancel':
            response = await fetch(window.location.pathname.replace(/\/dashboard$/, '/executions/' + encodeURIComponent(payload.executionId) + '/cancel'), { method: 'POST' });
            break;
          case 'requeue':
            response = await fetch(window.location.pathname.replace(/\/dashboard$/, '/deadletters/' + encodeURIComponent(payload.queuedJobId) + '/requeue'), { method: 'POST' });
            break;
          default:
            return;
        }

        if (!response?.ok) {
          document.getElementById('logMeta').textContent = 'Action failed: ' + (payload.action ?? 'unknown');
        }
      } catch {
        document.getElementById('logMeta').textContent = 'Action failed: network error';
      }
    }

    function escapeHtml(value) {
      return String(value ?? '')
        .replaceAll('&', '&amp;')
        .replaceAll('<', '&lt;')
        .replaceAll('>', '&gt;')
        .replaceAll('"', '&quot;')
        .replaceAll("'", '&#39;');
    }

    function formatTime(iso) {
      if (!iso) return '-';
      try { return new Date(iso).toLocaleTimeString([], {hour:'2-digit',minute:'2-digit',second:'2-digit'}); }
      catch { return iso; }
    }

    function openLogs(executionId, label) {
      selectedExecutionId = executionId;
      document.getElementById('logMeta').textContent = 'Live logs: ' + label;
      document.getElementById('logs').innerHTML = '<div class="empty-state">Connecting...</div>';

      document.querySelectorAll('tr[data-clickable]').forEach(tr => {
        tr.style.background = tr.dataset.execId === executionId ? 'var(--bg-card-hover)' : '';
      });

      if (logsSource) {
        logsSource.close();
      }

      const logsUrl = window.location.pathname.replace(/\/dashboard$/, '/executions/' + encodeURIComponent(executionId) + '/logs/stream');
      logsSource = new EventSource(logsUrl);
      logsSource.addEventListener('logs', (event) => {
        const payload = JSON.parse(event.data);
        renderLogs(payload ?? []);
      });
      logsSource.onerror = () => {
        document.getElementById('logMeta').textContent = 'Reconnecting logs for: ' + label;
      };
    }

    function renderLogs(logs) {
      const host = document.getElementById('logs');
      const existingIds = new Set();
      host.querySelectorAll('[data-log-id]').forEach(el => existingIds.add(el.dataset.logId));

      if (logs.length === 0 && host.children.length === 0) {
        host.innerHTML = '<div class="empty-state">No logs yet.</div>';
        return;
      }

      const placeholder = host.querySelector('.empty-state');
      if (placeholder) placeholder.remove();

      for (const log of logs) {
        const key = log.logId ?? (log.timestamp + '|' + log.message);
        if (existingIds.has(key)) continue;
        const item = document.createElement('div');
        item.className = 'log-entry new-item';
        item.dataset.logId = key;
        item.innerHTML = '<div class="log-header">'
          + '<span class="log-level log-level-' + escapeHtml(log.level) + '">' + escapeHtml(log.level) + '</span>'
          + '<span class="log-time">' + formatTime(log.timestamp) + '</span>'
          + '</div>'
          + '<div class="log-msg">' + escapeHtml(log.message) + '</div>';
        host.appendChild(item);
        item.addEventListener('animationend', () => item.classList.remove('new-item'), { once: true });
      }
    }

    // Track previous data fingerprints to skip unchanged sections
    let prevHash = {};
    function hashSection(arr) { return JSON.stringify(arr); }

    function setText(id, val) {
      const el = document.getElementById(id);
      const s = String(val);
      if (el.textContent !== s) el.textContent = s;
    }

    function formatMb(bytes) {
      if (bytes == null) return '-';
      return (bytes / 1024 / 1024).toFixed(1) + ' MB';
    }

    function formatDeltaMb(bytes) {
      if (bytes == null) return '-';
      const mb = bytes / 1024 / 1024;
      const prefix = mb > 0 ? '+' : '';
      return prefix + mb.toFixed(1) + ' MB';
    }

    function render(data) {
      setText('ts', new Date(data.timestamp).toLocaleString());
      setText('totalJobs', data.totalJobs ?? 0);
      setText('enabledJobs', data.enabledJobs ?? 0);
      setText('runningJobs', data.runningJobs ?? 0);
      setText('queuedJobs', data.queuedJobs ?? 0);
      setText('failedRecent', data.failedRecent ?? 0);
      setText('deadLetterJobs', data.deadLetterJobs ?? 0);
      setText('cpuUsage', ((data.runtime?.process?.cpuUsagePercent ?? 0)).toFixed(1) + '%');
      setText('workingSetMb', formatMb(data.runtime?.process?.workingSetBytes));
      setText('gcHeapMb', formatMb(data.runtime?.process?.gcHeapBytes));
      const draining = data.runtime?.isDraining;
      const modeEl = document.getElementById('nodeMode');
      const modeText = draining ? 'Draining' : 'Running';
      const modeCls = 'card-value ' + (draining ? 'warn' : 'ok');
      if (modeEl.textContent !== modeText) modeEl.textContent = modeText;
      if (modeEl.className !== modeCls) modeEl.className = modeCls;
      setText('nodeId', data.runtime?.nodeId ?? '');

      // --- Executions table (diff by execution id + status) ---
      const execData = data.recentExecutions ?? [];
      const execHash = hashSection(execData.map(e => e.executionId + '|' + e.status));
      if (execHash !== prevHash.exec) {
        prevHash.exec = execHash;
        const rows = document.getElementById('rows');
        const existingRows = {};
        rows.querySelectorAll('tr[data-exec-id]').forEach(tr => { existingRows[tr.dataset.execId] = tr; });
        const newIds = new Set(execData.map(e => e.executionId));

        // Remove rows no longer present
        for (const id of Object.keys(existingRows)) {
          if (!newIds.has(id)) existingRows[id].remove();
        }

        let prevTr = null;
        for (const e of execData) {
          let tr = existingRows[e.executionId];
          if (tr) {
            // Update status badge in-place
            const badge = tr.querySelector('.badge');
            if (badge) {
              const newCls = 'badge badge-' + e.status;
              if (badge.className !== newCls) { badge.className = newCls; badge.textContent = e.status; }
            }
            const durationCell = tr.querySelector('[data-col="duration"]');
            if (durationCell) {
              durationCell.innerHTML = (e.durationMs ?? 0).toFixed(0) + ' ms<div class="job-id">' + formatTime(e.startedAt) + '</div>';
            }
            const memoryCell = tr.querySelector('[data-col="memory"]');
            if (memoryCell) {
              memoryCell.innerHTML = 'Heap ' + formatDeltaMb(e.managedHeapDeltaBytes) + '<div class="job-id">WS ' + formatDeltaMb(e.workingSetDeltaBytes) + '</div>';
            }
            // Update error cell
            const errCell = tr.querySelector('.error-cell');
            if (errCell && errCell.textContent !== (e.errorMessage ?? '')) errCell.textContent = e.errorMessage ?? '';
            const actionCell = tr.querySelector('[data-col="action"]');
            if (actionCell) {
              actionCell.innerHTML = e.status === 'Running'
                ? '<button class="btn btn-danger btn-sm" data-action="cancel" data-execution-id="' + escapeHtml(e.executionId) + '">Cancel</button>'
                : '<span class="tag">-</span>';
              const cancelButton = actionCell.querySelector('button[data-action="cancel"]');
              if (cancelButton) {
                cancelButton.onclick = (event) => {
                  event.stopPropagation();
                  sendAction({ type: 'action', action: 'cancel', executionId: e.executionId });
                };
              }
            }
          } else {
            tr = document.createElement('tr');
            tr.setAttribute('data-clickable', '');
            tr.dataset.execId = e.executionId;
            tr.onclick = () => openLogs(e.executionId, e.jobName ?? e.jobId ?? e.executionId);
            tr.innerHTML = '<td><div class="exec-id">' + escapeHtml(e.executionId) + '</div></td>'
              + '<td><div class="job-name">' + escapeHtml(e.jobName ?? e.jobId) + '</div><div class="job-id">' + escapeHtml(e.jobId ?? '') + '</div></td>'
              + '<td><span class="tag">' + escapeHtml(e.queueName ?? 'direct') + '</span></td>'
              + '<td><span class="badge badge-' + e.status + '">' + e.status + '</span></td>'
              + '<td data-col="duration" style="font-size:12px;white-space:nowrap;">' + (e.durationMs ?? 0).toFixed(0) + ' ms<div class="job-id">' + formatTime(e.startedAt) + '</div></td>'
              + '<td data-col="memory" style="font-size:12px;white-space:nowrap;">Heap ' + formatDeltaMb(e.managedHeapDeltaBytes) + '<div class="job-id">WS ' + formatDeltaMb(e.workingSetDeltaBytes) + '</div></td>'
              + '<td style="font-size:12px;">' + escapeHtml(e.nodeId ?? '-') + '</td>'
              + '<td><div class="error-cell">' + escapeHtml(e.errorMessage ?? '') + '</div></td>';
            const actionCell = document.createElement('td');
            actionCell.setAttribute('data-col', 'action');
            actionCell.innerHTML = e.status === 'Running'
              ? '<button class="btn btn-danger btn-sm" data-action="cancel" data-execution-id="' + escapeHtml(e.executionId) + '">Cancel</button>'
              : '<span class="tag">-</span>';
            tr.appendChild(actionCell);
            if (prevTr && prevTr.nextSibling) {
              rows.insertBefore(tr, prevTr.nextSibling);
            } else if (!prevTr) {
              rows.prepend(tr);
            } else {
              rows.appendChild(tr);
            }
            const cancelButton = tr.querySelector('button[data-action=\"cancel\"]');
            if (cancelButton) {
              cancelButton.onclick = (event) => {
                event.stopPropagation();
                sendAction({ type: 'action', action: 'cancel', executionId: e.executionId });
              };
            }
          }
          tr.style.background = selectedExecutionId === e.executionId ? 'var(--bg-card-hover)' : '';
          prevTr = tr;
        }

        // Remove empty-state row if data exists
        const emptyRow = rows.querySelector('.empty-state');
        if (execData.length > 0 && emptyRow) emptyRow.closest('tr')?.remove();
        if (execData.length === 0 && !emptyRow) {
          rows.innerHTML = '<tr><td colspan="9" class="empty-state">No recent executions</td></tr>';
        }
      }

      // --- Queues (rebuild only on change) ---
      const queueData = data.queueByName ?? [];
      const queueHash = hashSection(queueData);
      if (queueHash !== prevHash.queues) {
        prevHash.queues = queueHash;
        const queues = document.getElementById('queues');
        queues.innerHTML = '';
        for (const q of queueData) {
          const item = document.createElement('div');
          item.className = 'list-item';
          item.innerHTML = '<div><div class="list-label">' + escapeHtml(q.queueName) + '</div>'
            + '<div class="list-sub">Non-concurrent queue</div></div>'
            + '<div class="list-actions">'
            + '<span class="tag">' + q.queueLength + ' queued</span>'
            + '<span class="tag' + (q.deadLetterLength > 0 ? ' tag-bad' : '') + '">' + q.deadLetterLength + ' DLQ</span>'
            + '</div>';
          queues.appendChild(item);
        }
        if (queueData.length === 0) {
          queues.innerHTML = '<div class="empty-state">No queues</div>';
        }
      }

      // --- Nodes (rebuild only on change) ---
      const nodeData = data.nodeGroups ?? [];
      const nodeHash = hashSection(nodeData);
      if (nodeHash !== prevHash.nodes) {
        prevHash.nodes = nodeHash;
        const nodes = document.getElementById('nodeGroups');
        nodes.innerHTML = '';
        for (const group of nodeData) {
          const item = document.createElement('div');
          item.className = 'list-item';
          item.innerHTML = '<div style="display:flex;align-items:center;gap:10px;">'
            + '<div class="node-dot" style="background:' + escapeHtml(group.color) + ';"></div>'
            + '<div><div class="list-label">' + escapeHtml(group.nodeId) + '</div>'
            + '<div class="list-sub">' + (group.executionCount ?? 0) + ' recent execution(s)</div></div></div>'
            + '<div class="list-actions">'
            + '<span class="tag' + (group.runningCount > 0 ? ' tag-ok' : '') + '">' + (group.runningCount ?? 0) + ' running</span>'
            + '</div>';
          nodes.appendChild(item);
        }
        if (nodeData.length === 0) {
          nodes.innerHTML = '<div class="empty-state">No node data</div>';
        }
      }

      // --- Jobs (rebuild only on change) ---
      const jobData = data.jobs ?? [];
      const jobHash = hashSection(jobData);
      if (jobHash !== prevHash.jobs) {
        prevHash.jobs = jobHash;
        const jobs = document.getElementById('jobs');
        jobs.innerHTML = '';
        for (const job of jobData) {
          const item = document.createElement('div');
          item.className = 'list-item';
          item.innerHTML = '<div><div class="list-label">' + escapeHtml(job.jobName ?? job.jobId) + '</div>'
            + '<div class="list-sub">' + escapeHtml(job.queueName ?? 'direct') + ' · '
            + '<span style="color:' + (job.enabled ? 'var(--ok)' : 'var(--ink-muted)') + ';">'
            + (job.enabled ? 'enabled' : 'disabled') + '</span></div></div>'
            + '<div class="list-actions">'
            + '<button class="btn btn-primary btn-sm" data-action="trigger" data-job-id="' + escapeHtml(job.jobId) + '">Trigger</button>'
            + '<button class="btn btn-ghost btn-sm" data-action="' + (job.enabled ? 'disable' : 'enable') + '" data-job-id="' + escapeHtml(job.jobId) + '">'
            + (job.enabled ? 'Disable' : 'Enable') + '</button>'
            + '</div>';
          jobs.appendChild(item);
        }
        if (jobData.length === 0) {
          jobs.innerHTML = '<div class="empty-state">No jobs registered</div>';
        }

        jobs.querySelectorAll('button[data-action]').forEach((button) => {
          button.onclick = () => {
            const action = button.getAttribute('data-action');
            const jobId = button.getAttribute('data-job-id');
            if (!action || !jobId) return;
            sendAction({ type: 'action', action, jobId });
          };
        });
      }

      const deadLetterData = data.deadLetters ?? [];
      const deadLetterHash = hashSection(deadLetterData);
      if (deadLetterHash !== prevHash.deadLetters) {
        prevHash.deadLetters = deadLetterHash;
        const deadLetters = document.getElementById('deadLetters');
        deadLetters.innerHTML = '';
        for (const item of deadLetterData) {
          const node = document.createElement('div');
          node.className = 'list-item';
          node.innerHTML = '<div><div class="list-label">' + escapeHtml(item.queueName ?? item.jobId) + '</div>'
            + '<div class="list-sub">' + escapeHtml(item.deadLetterReason ?? 'Unknown reason') + '</div>'
            + '<div class="list-sub">Trigger ' + escapeHtml(item.triggerId) + ' · ' + formatTime(item.deadLetteredAt) + '</div></div>'
            + '<div class="list-actions"><button class="btn btn-primary btn-sm" data-action="requeue" data-queued-job-id="' + escapeHtml(item.queuedJobId) + '">Requeue</button></div>';
          deadLetters.appendChild(node);
        }
        if (deadLetterData.length === 0) {
          deadLetters.innerHTML = '<div class="empty-state">No dead letters</div>';
        }

        deadLetters.querySelectorAll('button[data-action=\"requeue\"]').forEach((button) => {
          button.onclick = () => {
            const queuedJobId = button.getAttribute('data-queued-job-id');
            if (!queuedJobId) return;
            sendAction({ type: 'action', action: 'requeue', queuedJobId });
          };
        });
      }

      if (selectedExecutionId && !execData.some(e => e.executionId === selectedExecutionId)) {
        selectedExecutionId = null;
        document.getElementById('logMeta').textContent = 'Click an execution row to stream logs in real time.';
        document.getElementById('logs').innerHTML = '';
      }
    }

    function connect() {
      setLiveState('Connecting', '');
      const url = window.location.pathname.replace(/\/dashboard$/, '/dashboard/stream');

      if (summarySource) {
        summarySource.close();
      }

      summarySource = new EventSource(url);
      summarySource.onopen = () => setLiveState('Live', 'live');
      summarySource.onerror = () => setLiveState('Reconnecting', 'off');
      summarySource.addEventListener('summary', (event) => {
        render(JSON.parse(event.data));
      });
    }

    document.getElementById('drainBtn').onclick = () => sendAction({ type: 'action', action: 'drain' });
    document.getElementById('resumeBtn').onclick = () => sendAction({ type: 'action', action: 'resume' });

    connect();
  </script>
</body>
</html>
""";
            return Results.Content(html, "text/html");
        });

        return app;
    }

    private static async Task<object> BuildDashboardSummaryAsync(
        IJobStore jobStore,
        IExecutionStore executionStore,
        IQueueStore queueStore,
        ICronForgeRuntime runtime,
        CancellationToken ct)
    {
        var jobs = await jobStore.GetAllJobsAsync(ct);
        var enabledJobs = jobs.Count(j => j.Enabled);
        var runtimeSnapshot = await runtime.GetSnapshotAsync(ct);

        var runningByJob = new List<object>();
        var queueByName = new List<object>();
        var runningTotal = 0;
        var queuedTotal = 0;
        var deadLetterTotal = 0;

        foreach (var job in jobs)
        {
            var running = await executionStore.CountRunningExecutionsForJobAsync(job.JobId, ct);
            runningTotal += running;
            if (running > 0)
            {
                runningByJob.Add(new { jobId = job.JobId, running });
            }

            if (!job.AllowConcurrent)
            {
                var queueName = job.QueueName ?? job.JobId;
                var queueLength = await queueStore.GetQueueLengthAsync(queueName, ct);
                var deadLetterLength = await queueStore.GetDeadLetterLengthAsync(queueName, ct);
                queuedTotal += queueLength;
                deadLetterTotal += deadLetterLength;
                queueByName.Add(new { queueName, queueLength, deadLetterLength });
            }
        }

        var recent = await executionStore.GetRecentExecutionsAsync(20, ct);
        var failedRecent = recent.Count(e => e.Status is ExecutionStatus.Failed or ExecutionStatus.TimedOut);
        var deadLetters = await queueStore.GetDeadLettersAsync(null, 20, ct);
        var jobMap = jobs.ToDictionary(j => j.JobId, StringComparer.OrdinalIgnoreCase);
        var nodePalette = new[]
        {
            "#c84c2c",
            "#2563eb",
            "#1f7a4f",
            "#7c3aed",
            "#b7791f",
            "#b83232"
        };

        var nodeGroups = recent
            .GroupBy(e => string.IsNullOrWhiteSpace(e.NodeId) ? "unassigned" : e.NodeId!)
            .Select((group, index) => new
            {
                nodeId = group.Key,
                color = nodePalette[index % nodePalette.Length],
                executionCount = group.Count(),
                runningCount = group.Count(e => e.Status == ExecutionStatus.Running)
            })
            .ToList();

        return new
        {
            timestamp = DateTimeOffset.UtcNow,
            totalJobs = jobs.Count,
            enabledJobs,
            runningJobs = runningTotal,
            queuedJobs = queuedTotal,
            deadLetterJobs = deadLetterTotal,
            failedRecent,
            runtime = runtimeSnapshot,
            runningByJob,
            queueByName,
            nodeGroups,
            deadLetters = deadLetters.Select(item => new
            {
                item.QueuedJobId,
                item.JobId,
                item.TriggerId,
                item.QueueName,
                item.DeadLetteredAt,
                item.DeadLetterReason,
                item.AttemptCount
            }),
            jobs = jobs.Select(job => new
            {
                job.JobId,
                job.JobName,
                job.Enabled,
                job.AllowConcurrent,
                queueName = job.QueueName ?? (job.AllowConcurrent ? "direct" : job.JobId)
            }),
            recentExecutions = recent.Select(e => new
            {
                e.ExecutionId,
                e.JobId,
                jobName = jobMap.TryGetValue(e.JobId, out var job) ? job.JobName ?? job.JobId : e.JobId,
                queueName = jobMap.TryGetValue(e.JobId, out var jobDefinition)
                    ? jobDefinition.QueueName ?? (jobDefinition.AllowConcurrent ? "direct" : jobDefinition.JobId)
                    : "direct",
                status = e.Status.ToString(),
                e.ScheduledFireTime,
                e.StartedAt,
                e.CompletedAt,
                durationMs = e.DurationMs ?? (e.StartedAt.HasValue
                    ? ((e.CompletedAt ?? DateTimeOffset.UtcNow) - e.StartedAt.Value).TotalMilliseconds
                    : 0d),
                e.ErrorMessage,
                e.NodeId,
                e.WorkingSetDeltaBytes,
                e.ManagedHeapDeltaBytes
            })
        };
    }

}
