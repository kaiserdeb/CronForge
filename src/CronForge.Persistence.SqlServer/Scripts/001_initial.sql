IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = 'cronforge')
BEGIN
    EXEC('CREATE SCHEMA [cronforge]');
END;

CREATE TABLE [cronforge].[jobs] (
    job_id NVARCHAR(200) NOT NULL PRIMARY KEY,
    job_name NVARCHAR(256) NULL,
    job_type NVARCHAR(1024) NOT NULL,
    description NVARCHAR(MAX) NULL,
    allow_concurrent BIT NOT NULL,
    queue_name NVARCHAR(200) NULL,
    max_retry_count INT NOT NULL,
    retry_initial_delay_ticks BIGINT NULL,
    timeout_ticks BIGINT NULL,
    method_name NVARCHAR(256) NULL,
    job_data NVARCHAR(MAX) NOT NULL,
    enabled BIT NOT NULL,
    created_at DATETIMEOFFSET NOT NULL
);

CREATE TABLE [cronforge].[triggers] (
    trigger_id NVARCHAR(200) NOT NULL PRIMARY KEY,
    job_id NVARCHAR(200) NOT NULL,
    cron_expression NVARCHAR(200) NOT NULL,
    timezone_id NVARCHAR(200) NULL,
    start_at DATETIMEOFFSET NULL,
    end_at DATETIMEOFFSET NULL,
    misfire_policy INT NOT NULL CONSTRAINT DF_cronforge_triggers_misfire DEFAULT 0,
    next_fire_time DATETIMEOFFSET NULL,
    last_fire_time DATETIMEOFFSET NULL,
    state INT NOT NULL
);
CREATE INDEX IX_triggers_job_id ON [cronforge].[triggers](job_id);
CREATE INDEX IX_triggers_next_fire_time ON [cronforge].[triggers](next_fire_time);

CREATE TABLE [cronforge].[executions] (
    execution_id NVARCHAR(64) NOT NULL PRIMARY KEY,
    job_id NVARCHAR(200) NOT NULL,
    trigger_id NVARCHAR(200) NOT NULL,
    execution_key NVARCHAR(512) NULL,
    fencing_token BIGINT NOT NULL CONSTRAINT DF_cronforge_executions_fencing DEFAULT 0,
    status INT NOT NULL,
    scheduled_fire_time DATETIMEOFFSET NOT NULL,
    started_at DATETIMEOFFSET NULL,
    completed_at DATETIMEOFFSET NULL,
    error_message NVARCHAR(MAX) NULL,
    error_stack_trace NVARCHAR(MAX) NULL,
    retry_count INT NOT NULL,
    node_id NVARCHAR(200) NULL,
    duration_ms FLOAT NULL,
    working_set_start_bytes BIGINT NULL,
    working_set_end_bytes BIGINT NULL,
    working_set_delta_bytes BIGINT NULL,
    managed_heap_start_bytes BIGINT NULL,
    managed_heap_end_bytes BIGINT NULL,
    managed_heap_delta_bytes BIGINT NULL
);
CREATE INDEX IX_executions_job_status ON [cronforge].[executions](job_id, status);
CREATE UNIQUE INDEX IX_executions_execution_key ON [cronforge].[executions](execution_key) WHERE execution_key IS NOT NULL;

CREATE TABLE [cronforge].[job_fencing] (
    job_id NVARCHAR(200) NOT NULL PRIMARY KEY,
    last_fencing_token BIGINT NOT NULL
);

CREATE TABLE [cronforge].[queued_jobs] (
    queued_job_id NVARCHAR(64) NOT NULL PRIMARY KEY,
    queue_name NVARCHAR(200) NOT NULL,
    job_id NVARCHAR(200) NOT NULL,
    trigger_id NVARCHAR(200) NOT NULL,
    scheduled_fire_time DATETIMEOFFSET NOT NULL,
    enqueued_at DATETIMEOFFSET NOT NULL,
    available_at DATETIMEOFFSET NOT NULL,
    priority INT NOT NULL,
    attempt_count INT NOT NULL CONSTRAINT DF_cronforge_queued_jobs_attempt_count DEFAULT 0,
    dead_lettered_at DATETIMEOFFSET NULL,
    dead_letter_reason NVARCHAR(MAX) NULL
);
CREATE INDEX IX_queued_jobs_queue_order ON [cronforge].[queued_jobs](queue_name, priority DESC, available_at, enqueued_at, queued_job_id);

CREATE TABLE [cronforge].[execution_logs] (
    log_id NVARCHAR(64) NOT NULL PRIMARY KEY,
    execution_id NVARCHAR(64) NOT NULL,
    message NVARCHAR(MAX) NOT NULL,
    level INT NOT NULL,
    timestamp DATETIMEOFFSET NOT NULL
);
CREATE INDEX IX_execution_logs_execution_ts ON [cronforge].[execution_logs](execution_id, timestamp);
