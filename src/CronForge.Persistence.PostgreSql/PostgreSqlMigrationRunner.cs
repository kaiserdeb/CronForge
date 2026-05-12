using Npgsql;

namespace CronForge.Persistence.PostgreSql;

public static class PostgreSqlMigrationRunner
{
    public static async Task<int> RunAsync(NpgsqlConnection connection, string schema, CancellationToken ct = default)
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

    private static async Task EnsureMigrationTableAsync(NpgsqlConnection connection, string schema, CancellationToken ct)
    {
        var sql = $@"
CREATE SCHEMA IF NOT EXISTS ""{schema}"";

CREATE TABLE IF NOT EXISTS ""{schema}"".""schema_migrations"" (
    migration_id TEXT PRIMARY KEY,
    applied_at TIMESTAMPTZ NOT NULL
);";

        await ExecuteSqlAsync(connection, sql, ct);
    }

    private static async Task<bool> IsAppliedAsync(NpgsqlConnection connection, string schema, string migrationId, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT COUNT(1)
            FROM "{schema}"."schema_migrations"
            WHERE migration_id = @migrationId;
            """;
        PostgreSqlDb.AddParameter(command, "@migrationId", migrationId);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct) ?? 0) > 0;
    }

    private static async Task MarkAppliedAsync(NpgsqlConnection connection, string schema, string migrationId, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            INSERT INTO "{schema}"."schema_migrations" (migration_id, applied_at)
            VALUES (@migrationId, @appliedAt);
            """;
        PostgreSqlDb.AddParameter(command, "@migrationId", migrationId);
        PostgreSqlDb.AddParameter(command, "@appliedAt", DateTimeOffset.UtcNow);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task ExecuteSqlAsync(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct);
    }

    private static IReadOnlyList<PostgreSqlMigration> GetMigrations(string schema) =>
    [
        new("001_initial", $@"
CREATE TABLE IF NOT EXISTS ""{schema}"".""jobs"" (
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

CREATE TABLE IF NOT EXISTS ""{schema}"".""triggers"" (
    trigger_id TEXT PRIMARY KEY,
    job_id TEXT NOT NULL,
    cron_expression TEXT NOT NULL,
    timezone_id TEXT NULL,
    start_at TIMESTAMPTZ NULL,
    end_at TIMESTAMPTZ NULL,
    next_fire_time TIMESTAMPTZ NULL,
    last_fire_time TIMESTAMPTZ NULL,
    state INTEGER NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_triggers_job_id ON ""{schema}"".""triggers""(job_id);
CREATE INDEX IF NOT EXISTS ix_triggers_next_fire_time ON ""{schema}"".""triggers""(next_fire_time);

CREATE TABLE IF NOT EXISTS ""{schema}"".""executions"" (
    execution_id TEXT PRIMARY KEY,
    job_id TEXT NOT NULL,
    trigger_id TEXT NOT NULL,
    status INTEGER NOT NULL,
    scheduled_fire_time TIMESTAMPTZ NOT NULL,
    started_at TIMESTAMPTZ NULL,
    completed_at TIMESTAMPTZ NULL,
    error_message TEXT NULL,
    error_stack_trace TEXT NULL,
    retry_count INTEGER NOT NULL,
    node_id TEXT NULL
);
CREATE INDEX IF NOT EXISTS ix_executions_job_status ON ""{schema}"".""executions""(job_id, status);

CREATE TABLE IF NOT EXISTS ""{schema}"".""queued_jobs"" (
    queued_job_id TEXT PRIMARY KEY,
    queue_name TEXT NOT NULL,
    job_id TEXT NOT NULL,
    trigger_id TEXT NOT NULL,
    scheduled_fire_time TIMESTAMPTZ NOT NULL,
    enqueued_at TIMESTAMPTZ NOT NULL,
    priority INTEGER NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_queued_jobs_queue_order ON ""{schema}"".""queued_jobs""(queue_name, priority DESC, enqueued_at, queued_job_id);

CREATE TABLE IF NOT EXISTS ""{schema}"".""execution_logs"" (
    log_id TEXT PRIMARY KEY,
    execution_id TEXT NOT NULL,
    message TEXT NOT NULL,
    level INTEGER NOT NULL,
    timestamp TIMESTAMPTZ NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_execution_logs_execution_ts ON ""{schema}"".""execution_logs""(execution_id, timestamp);"),
        new("002_phase_a_hardening", $@"
ALTER TABLE ""{schema}"".""triggers""
    ADD COLUMN IF NOT EXISTS misfire_policy INTEGER NOT NULL DEFAULT 0;

ALTER TABLE ""{schema}"".""executions""
    ADD COLUMN IF NOT EXISTS execution_key TEXT NULL;

ALTER TABLE ""{schema}"".""executions""
    ADD COLUMN IF NOT EXISTS fencing_token BIGINT NOT NULL DEFAULT 0;

CREATE UNIQUE INDEX IF NOT EXISTS ix_executions_execution_key ON ""{schema}"".""executions""(execution_key) WHERE execution_key IS NOT NULL;

CREATE TABLE IF NOT EXISTS ""{schema}"".""job_fencing"" (
    job_id TEXT PRIMARY KEY,
    last_fencing_token BIGINT NOT NULL
);"),
        new("003_phase_b_persistence", $@"
ALTER TABLE ""{schema}"".""queued_jobs""
    ADD COLUMN IF NOT EXISTS available_at TIMESTAMPTZ NOT NULL DEFAULT NOW();

ALTER TABLE ""{schema}"".""queued_jobs""
    ADD COLUMN IF NOT EXISTS attempt_count INTEGER NOT NULL DEFAULT 0;

ALTER TABLE ""{schema}"".""queued_jobs""
    ADD COLUMN IF NOT EXISTS dead_lettered_at TIMESTAMPTZ NULL;

ALTER TABLE ""{schema}"".""queued_jobs""
    ADD COLUMN IF NOT EXISTS dead_letter_reason TEXT NULL;

CREATE TABLE IF NOT EXISTS ""{schema}"".""job_messages"" (
    message_id TEXT PRIMARY KEY,
    job_id TEXT NULL,
    job_type_name TEXT NULL,
    method_name TEXT NULL,
    idempotency_key TEXT NULL,
    payload_json TEXT NOT NULL,
    created_at TIMESTAMPTZ NOT NULL,
    available_at TIMESTAMPTZ NOT NULL,
    locked_until TIMESTAMPTZ NULL,
    locked_by TEXT NULL,
    delivery_count INTEGER NOT NULL DEFAULT 0,
    status INTEGER NOT NULL DEFAULT 0,
    completed_at TIMESTAMPTZ NULL,
    last_error TEXT NULL
);
CREATE INDEX IF NOT EXISTS ix_job_messages_status_available ON ""{schema}"".""job_messages""(status, available_at, locked_until);

CREATE TABLE IF NOT EXISTS ""{schema}"".""message_inbox"" (
    message_id TEXT PRIMARY KEY,
    processed_at TIMESTAMPTZ NOT NULL,
    node_id TEXT NULL
);"),
        new("004_execution_metrics", $@"
ALTER TABLE ""{schema}"".""executions""
    ADD COLUMN IF NOT EXISTS duration_ms DOUBLE PRECISION NULL;

ALTER TABLE ""{schema}"".""executions""
    ADD COLUMN IF NOT EXISTS working_set_start_bytes BIGINT NULL;

ALTER TABLE ""{schema}"".""executions""
    ADD COLUMN IF NOT EXISTS working_set_end_bytes BIGINT NULL;

ALTER TABLE ""{schema}"".""executions""
    ADD COLUMN IF NOT EXISTS working_set_delta_bytes BIGINT NULL;

ALTER TABLE ""{schema}"".""executions""
    ADD COLUMN IF NOT EXISTS managed_heap_start_bytes BIGINT NULL;

ALTER TABLE ""{schema}"".""executions""
    ADD COLUMN IF NOT EXISTS managed_heap_end_bytes BIGINT NULL;

ALTER TABLE ""{schema}"".""executions""
    ADD COLUMN IF NOT EXISTS managed_heap_delta_bytes BIGINT NULL;")
    ];

    private sealed record PostgreSqlMigration(string Id, string Sql);
}
