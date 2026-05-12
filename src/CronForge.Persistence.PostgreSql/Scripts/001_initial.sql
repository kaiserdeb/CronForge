CREATE SCHEMA IF NOT EXISTS "cronforge";

CREATE TABLE "cronforge"."jobs" (
    job_id TEXT PRIMARY KEY,
    job_name TEXT NULL,
    job_type TEXT NOT NULL,
    description TEXT NULL,
    allow_concurrent BOOLEAN NOT NULL,
    queue_name TEXT NULL,
    max_retry_count INTEGER NOT NULL,
    retry_initial_delay_ticks BIGINT NULL,
    timeout_ticks BIGINT NULL,
    method_name TEXT NULL,
    job_data TEXT NOT NULL,
    enabled BOOLEAN NOT NULL,
    created_at TIMESTAMPTZ NOT NULL
);

CREATE TABLE "cronforge"."triggers" (
    trigger_id TEXT PRIMARY KEY,
    job_id TEXT NOT NULL,
    cron_expression TEXT NOT NULL,
    timezone_id TEXT NULL,
    start_at TIMESTAMPTZ NULL,
    end_at TIMESTAMPTZ NULL,
    misfire_policy INTEGER NOT NULL DEFAULT 0,
    next_fire_time TIMESTAMPTZ NULL,
    last_fire_time TIMESTAMPTZ NULL,
    state INTEGER NOT NULL
);
CREATE INDEX ix_triggers_job_id ON "cronforge"."triggers"(job_id);
CREATE INDEX ix_triggers_next_fire_time ON "cronforge"."triggers"(next_fire_time);

CREATE TABLE "cronforge"."executions" (
    execution_id TEXT PRIMARY KEY,
    job_id TEXT NOT NULL,
    trigger_id TEXT NOT NULL,
    execution_key TEXT NULL,
    fencing_token BIGINT NOT NULL DEFAULT 0,
    status INTEGER NOT NULL,
    scheduled_fire_time TIMESTAMPTZ NOT NULL,
    started_at TIMESTAMPTZ NULL,
    completed_at TIMESTAMPTZ NULL,
    error_message TEXT NULL,
    error_stack_trace TEXT NULL,
    retry_count INTEGER NOT NULL,
    node_id TEXT NULL,
    duration_ms DOUBLE PRECISION NULL,
    working_set_start_bytes BIGINT NULL,
    working_set_end_bytes BIGINT NULL,
    working_set_delta_bytes BIGINT NULL,
    managed_heap_start_bytes BIGINT NULL,
    managed_heap_end_bytes BIGINT NULL,
    managed_heap_delta_bytes BIGINT NULL
);
CREATE INDEX ix_executions_job_status ON "cronforge"."executions"(job_id, status);
CREATE UNIQUE INDEX ix_executions_execution_key ON "cronforge"."executions"(execution_key) WHERE execution_key IS NOT NULL;

CREATE TABLE "cronforge"."job_fencing" (
    job_id TEXT PRIMARY KEY,
    last_fencing_token BIGINT NOT NULL
);

CREATE TABLE "cronforge"."queued_jobs" (
    queued_job_id TEXT PRIMARY KEY,
    queue_name TEXT NOT NULL,
    job_id TEXT NOT NULL,
    trigger_id TEXT NOT NULL,
    scheduled_fire_time TIMESTAMPTZ NOT NULL,
    enqueued_at TIMESTAMPTZ NOT NULL,
    available_at TIMESTAMPTZ NOT NULL,
    priority INTEGER NOT NULL,
    attempt_count INTEGER NOT NULL DEFAULT 0,
    dead_lettered_at TIMESTAMPTZ NULL,
    dead_letter_reason TEXT NULL
);
CREATE INDEX ix_queued_jobs_queue_order ON "cronforge"."queued_jobs"(queue_name, priority DESC, available_at, enqueued_at, queued_job_id);

CREATE TABLE "cronforge"."execution_logs" (
    log_id TEXT PRIMARY KEY,
    execution_id TEXT NOT NULL,
    message TEXT NOT NULL,
    level INTEGER NOT NULL,
    timestamp TIMESTAMPTZ NOT NULL
);
CREATE INDEX ix_execution_logs_execution_ts ON "cronforge"."execution_logs"(execution_id, timestamp);
