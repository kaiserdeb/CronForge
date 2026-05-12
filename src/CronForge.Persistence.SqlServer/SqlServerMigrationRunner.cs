using Microsoft.Data.SqlClient;

namespace CronForge.Persistence.SqlServer;

public static class SqlServerMigrationRunner
{
    public static async Task<int> RunAsync(SqlConnection connection, string schema, CancellationToken ct = default)
    {
        await EnsureMigrationTableAsync(connection, schema, ct);

        var applied = 0;
        foreach (var migration in GetMigrations(schema))
        {
            if (await IsAppliedAsync(connection, schema, migration.Id, ct))
                continue;

            await ExecuteSqlAsync(connection, migration.Sql, ct);
            await MarkAppliedAsync(connection, schema, migration.Id, ct);
            applied++;
        }

        return applied;
    }

    private static async Task EnsureMigrationTableAsync(SqlConnection connection, string schema, CancellationToken ct)
    {
        var sql = $@"
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = '{schema}')
BEGIN
    EXEC('CREATE SCHEMA [{schema}]');
END;

IF OBJECT_ID(N'[{schema}].[schema_migrations]', N'U') IS NULL
BEGIN
    CREATE TABLE [{schema}].[schema_migrations] (
        migration_id NVARCHAR(100) NOT NULL PRIMARY KEY,
        applied_at DATETIMEOFFSET NOT NULL
    );
END;";

        await ExecuteSqlAsync(connection, sql, ct);
    }

    private static async Task<bool> IsAppliedAsync(SqlConnection connection, string schema, string migrationId, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT COUNT(1)
            FROM [{schema}].[schema_migrations]
            WHERE migration_id = @migrationId;
            """;
        SqlServerDb.AddParameter(command, "@migrationId", migrationId);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct) ?? 0) > 0;
    }

    private static async Task MarkAppliedAsync(SqlConnection connection, string schema, string migrationId, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            INSERT INTO [{schema}].[schema_migrations] (migration_id, applied_at)
            VALUES (@migrationId, @appliedAt);
            """;
        SqlServerDb.AddParameter(command, "@migrationId", migrationId);
        SqlServerDb.AddParameter(command, "@appliedAt", DateTimeOffset.UtcNow);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task ExecuteSqlAsync(SqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct);
    }

    private static IReadOnlyList<SqlMigration> GetMigrations(string schema) =>
    [
        new("001_initial", $@"
IF OBJECT_ID(N'[{schema}].[jobs]', N'U') IS NULL
BEGIN
    CREATE TABLE [{schema}].[jobs] (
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
END;

IF OBJECT_ID(N'[{schema}].[triggers]', N'U') IS NULL
BEGIN
    CREATE TABLE [{schema}].[triggers] (
        trigger_id NVARCHAR(200) NOT NULL PRIMARY KEY,
        job_id NVARCHAR(200) NOT NULL,
        cron_expression NVARCHAR(200) NOT NULL,
        timezone_id NVARCHAR(200) NULL,
        start_at DATETIMEOFFSET NULL,
        end_at DATETIMEOFFSET NULL,
        next_fire_time DATETIMEOFFSET NULL,
        last_fire_time DATETIMEOFFSET NULL,
        state INT NOT NULL
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_triggers_job_id' AND object_id = OBJECT_ID(N'[{schema}].[triggers]'))
BEGIN
    CREATE INDEX IX_triggers_job_id ON [{schema}].[triggers](job_id);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_triggers_next_fire_time' AND object_id = OBJECT_ID(N'[{schema}].[triggers]'))
BEGIN
    CREATE INDEX IX_triggers_next_fire_time ON [{schema}].[triggers](next_fire_time);
END;

IF OBJECT_ID(N'[{schema}].[executions]', N'U') IS NULL
BEGIN
    CREATE TABLE [{schema}].[executions] (
        execution_id NVARCHAR(64) NOT NULL PRIMARY KEY,
        job_id NVARCHAR(200) NOT NULL,
        trigger_id NVARCHAR(200) NOT NULL,
        status INT NOT NULL,
        scheduled_fire_time DATETIMEOFFSET NOT NULL,
        started_at DATETIMEOFFSET NULL,
        completed_at DATETIMEOFFSET NULL,
        error_message NVARCHAR(MAX) NULL,
        error_stack_trace NVARCHAR(MAX) NULL,
        retry_count INT NOT NULL,
        node_id NVARCHAR(200) NULL
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_executions_job_status' AND object_id = OBJECT_ID(N'[{schema}].[executions]'))
BEGIN
    CREATE INDEX IX_executions_job_status ON [{schema}].[executions](job_id, status);
END;

IF OBJECT_ID(N'[{schema}].[queued_jobs]', N'U') IS NULL
BEGIN
    CREATE TABLE [{schema}].[queued_jobs] (
        queued_job_id NVARCHAR(64) NOT NULL PRIMARY KEY,
        queue_name NVARCHAR(200) NOT NULL,
        job_id NVARCHAR(200) NOT NULL,
        trigger_id NVARCHAR(200) NOT NULL,
        scheduled_fire_time DATETIMEOFFSET NOT NULL,
        enqueued_at DATETIMEOFFSET NOT NULL,
        priority INT NOT NULL
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_queued_jobs_queue_order' AND object_id = OBJECT_ID(N'[{schema}].[queued_jobs]'))
BEGIN
    CREATE INDEX IX_queued_jobs_queue_order ON [{schema}].[queued_jobs](queue_name, priority DESC, enqueued_at, queued_job_id);
END;

IF OBJECT_ID(N'[{schema}].[execution_logs]', N'U') IS NULL
BEGIN
    CREATE TABLE [{schema}].[execution_logs] (
        log_id NVARCHAR(64) NOT NULL PRIMARY KEY,
        execution_id NVARCHAR(64) NOT NULL,
        message NVARCHAR(MAX) NOT NULL,
        level INT NOT NULL,
        timestamp DATETIMEOFFSET NOT NULL
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_execution_logs_execution_ts' AND object_id = OBJECT_ID(N'[{schema}].[execution_logs]'))
BEGIN
    CREATE INDEX IX_execution_logs_execution_ts ON [{schema}].[execution_logs](execution_id, timestamp);
END;"),
        new("002_phase_a_hardening", $@"
IF COL_LENGTH('{schema}.triggers', 'misfire_policy') IS NULL
BEGIN
    ALTER TABLE [{schema}].[triggers]
    ADD misfire_policy INT NOT NULL CONSTRAINT DF_{schema}_triggers_misfire DEFAULT 0;
END;

IF COL_LENGTH('{schema}.executions', 'execution_key') IS NULL
BEGIN
    ALTER TABLE [{schema}].[executions] ADD execution_key NVARCHAR(512) NULL;
END;

IF COL_LENGTH('{schema}.executions', 'fencing_token') IS NULL
BEGIN
    ALTER TABLE [{schema}].[executions]
    ADD fencing_token BIGINT NOT NULL CONSTRAINT DF_{schema}_executions_fencing DEFAULT 0;
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_executions_execution_key' AND object_id = OBJECT_ID(N'[{schema}].[executions]'))
BEGIN
    EXEC(N'CREATE UNIQUE INDEX IX_executions_execution_key ON [{schema}].[executions](execution_key) WHERE execution_key IS NOT NULL;');
END;

IF OBJECT_ID(N'[{schema}].[job_fencing]', N'U') IS NULL
BEGIN
    CREATE TABLE [{schema}].[job_fencing] (
        job_id NVARCHAR(200) NOT NULL PRIMARY KEY,
        last_fencing_token BIGINT NOT NULL
    );
END;"),
        new("003_phase_b_persistence", $@"
IF COL_LENGTH('{schema}.queued_jobs', 'available_at') IS NULL
BEGIN
    ALTER TABLE [{schema}].[queued_jobs] ADD available_at DATETIMEOFFSET NOT NULL CONSTRAINT DF_{schema}_queued_jobs_available_at DEFAULT SYSUTCDATETIME();
END;

IF COL_LENGTH('{schema}.queued_jobs', 'attempt_count') IS NULL
BEGIN
    ALTER TABLE [{schema}].[queued_jobs] ADD attempt_count INT NOT NULL CONSTRAINT DF_{schema}_queued_jobs_attempt_count DEFAULT 0;
END;

IF COL_LENGTH('{schema}.queued_jobs', 'dead_lettered_at') IS NULL
BEGIN
    ALTER TABLE [{schema}].[queued_jobs] ADD dead_lettered_at DATETIMEOFFSET NULL;
END;

IF COL_LENGTH('{schema}.queued_jobs', 'dead_letter_reason') IS NULL
BEGIN
    ALTER TABLE [{schema}].[queued_jobs] ADD dead_letter_reason NVARCHAR(MAX) NULL;
END;

IF OBJECT_ID(N'[{schema}].[job_messages]', N'U') IS NULL
BEGIN
    CREATE TABLE [{schema}].[job_messages] (
        message_id NVARCHAR(64) NOT NULL PRIMARY KEY,
        job_id NVARCHAR(200) NULL,
        job_type_name NVARCHAR(1024) NULL,
        method_name NVARCHAR(256) NULL,
        idempotency_key NVARCHAR(256) NULL,
        payload_json NVARCHAR(MAX) NOT NULL,
        created_at DATETIMEOFFSET NOT NULL,
        available_at DATETIMEOFFSET NOT NULL,
        locked_until DATETIMEOFFSET NULL,
        locked_by NVARCHAR(200) NULL,
        delivery_count INT NOT NULL CONSTRAINT DF_{schema}_job_messages_delivery_count DEFAULT 0,
        status INT NOT NULL CONSTRAINT DF_{schema}_job_messages_status DEFAULT 0,
        completed_at DATETIMEOFFSET NULL,
        last_error NVARCHAR(MAX) NULL
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_job_messages_status_available' AND object_id = OBJECT_ID(N'[{schema}].[job_messages]'))
BEGIN
    CREATE INDEX IX_job_messages_status_available ON [{schema}].[job_messages](status, available_at, locked_until);
END;

IF OBJECT_ID(N'[{schema}].[message_inbox]', N'U') IS NULL
BEGIN
    CREATE TABLE [{schema}].[message_inbox] (
        message_id NVARCHAR(64) NOT NULL PRIMARY KEY,
        processed_at DATETIMEOFFSET NOT NULL,
        node_id NVARCHAR(200) NULL
    );
END;"),
        new("004_execution_metrics", $@"
IF COL_LENGTH('{schema}.executions', 'duration_ms') IS NULL
BEGIN
    ALTER TABLE [{schema}].[executions] ADD duration_ms FLOAT NULL;
END;

IF COL_LENGTH('{schema}.executions', 'working_set_start_bytes') IS NULL
BEGIN
    ALTER TABLE [{schema}].[executions] ADD working_set_start_bytes BIGINT NULL;
END;

IF COL_LENGTH('{schema}.executions', 'working_set_end_bytes') IS NULL
BEGIN
    ALTER TABLE [{schema}].[executions] ADD working_set_end_bytes BIGINT NULL;
END;

IF COL_LENGTH('{schema}.executions', 'working_set_delta_bytes') IS NULL
BEGIN
    ALTER TABLE [{schema}].[executions] ADD working_set_delta_bytes BIGINT NULL;
END;

IF COL_LENGTH('{schema}.executions', 'managed_heap_start_bytes') IS NULL
BEGIN
    ALTER TABLE [{schema}].[executions] ADD managed_heap_start_bytes BIGINT NULL;
END;

IF COL_LENGTH('{schema}.executions', 'managed_heap_end_bytes') IS NULL
BEGIN
    ALTER TABLE [{schema}].[executions] ADD managed_heap_end_bytes BIGINT NULL;
END;

IF COL_LENGTH('{schema}.executions', 'managed_heap_delta_bytes') IS NULL
BEGIN
    ALTER TABLE [{schema}].[executions] ADD managed_heap_delta_bytes BIGINT NULL;
END;")
    ];

    private sealed record SqlMigration(string Id, string Sql);
}
