using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.SqlServer;

internal sealed class SqlServerQueueStore : IQueueStore
{
    private readonly SqlServerDb _db;

    public SqlServerQueueStore(SqlServerDb db)
    {
        _db = db;
    }

    public async Task EnqueueAsync(QueuedJob job, CancellationToken ct = default)
    {
        var queueName = string.IsNullOrWhiteSpace(job.QueueName) ? job.JobId : job.QueueName;
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            INSERT INTO {_db.Table("queued_jobs")}
                (queued_job_id, queue_name, job_id, trigger_id, scheduled_fire_time, enqueued_at, available_at, priority, attempt_count, dead_lettered_at, dead_letter_reason)
            VALUES
                (@queuedJobId, @queueName, @jobId, @triggerId, @scheduledFireTime, @enqueuedAt, @availableAt, @priority, @attemptCount, @deadLetteredAt, @deadLetterReason);
            """;
        SqlServerDb.AddParameter(command, "@queuedJobId", job.QueuedJobId);
        SqlServerDb.AddParameter(command, "@queueName", queueName);
        SqlServerDb.AddParameter(command, "@jobId", job.JobId);
        SqlServerDb.AddParameter(command, "@triggerId", job.TriggerId);
        SqlServerDb.AddParameter(command, "@scheduledFireTime", job.ScheduledFireTime);
        SqlServerDb.AddParameter(command, "@enqueuedAt", job.EnqueuedAt);
        SqlServerDb.AddParameter(command, "@availableAt", job.AvailableAt);
        SqlServerDb.AddParameter(command, "@priority", job.Priority);
        SqlServerDb.AddParameter(command, "@attemptCount", job.AttemptCount);
        SqlServerDb.AddParameter(command, "@deadLetteredAt", job.DeadLetteredAt);
        SqlServerDb.AddParameter(command, "@deadLetterReason", job.DeadLetterReason);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<QueuedJob?> DequeueAsync(string queueName, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            ;WITH cte AS (
                SELECT TOP (1) queued_job_id, queue_name, job_id, trigger_id, scheduled_fire_time, enqueued_at, available_at, priority, attempt_count, dead_lettered_at, dead_letter_reason
                FROM {_db.Table("queued_jobs")} WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE queue_name = @queueName
                  AND dead_lettered_at IS NULL
                  AND available_at <= @now
                ORDER BY priority DESC, available_at ASC, enqueued_at ASC, queued_job_id ASC
            )
            DELETE FROM cte
            OUTPUT deleted.queued_job_id, deleted.queue_name, deleted.job_id, deleted.trigger_id,
                   deleted.scheduled_fire_time, deleted.enqueued_at, deleted.available_at,
                   deleted.priority, deleted.attempt_count, deleted.dead_lettered_at, deleted.dead_letter_reason;
            """;
        SqlServerDb.AddParameter(command, "@queueName", queueName);
        SqlServerDb.AddParameter(command, "@now", DateTimeOffset.UtcNow);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return new QueuedJob
        {
            QueuedJobId = (string)reader["queued_job_id"],
            QueueName = (string)reader["queue_name"],
            JobId = (string)reader["job_id"],
            TriggerId = (string)reader["trigger_id"],
            ScheduledFireTime = (DateTimeOffset)reader["scheduled_fire_time"],
            EnqueuedAt = (DateTimeOffset)reader["enqueued_at"],
            AvailableAt = (DateTimeOffset)reader["available_at"],
            Priority = (int)reader["priority"],
            AttemptCount = (int)reader["attempt_count"],
            DeadLetteredAt = reader["dead_lettered_at"] is DBNull ? null : (DateTimeOffset)reader["dead_lettered_at"],
            DeadLetterReason = reader["dead_letter_reason"] is DBNull ? null : (string)reader["dead_letter_reason"]
        };
    }

    public async Task<int> GetQueueLengthAsync(string queueName, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT COUNT(1)
            FROM {_db.Table("queued_jobs")}
            WHERE queue_name = @queueName
              AND dead_lettered_at IS NULL;
            """;
        SqlServerDb.AddParameter(command, "@queueName", queueName);
        return (int)(await command.ExecuteScalarAsync(ct) ?? 0);
    }

    public async Task MoveToDeadLetterAsync(QueuedJob job, string reason, CancellationToken ct = default)
    {
        var deadLettered = job with
        {
            DeadLetteredAt = DateTimeOffset.UtcNow,
            DeadLetterReason = reason
        };

        await EnqueueAsync(deadLettered, ct);
    }

    public async Task<int> GetDeadLetterLengthAsync(string queueName, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT COUNT(1)
            FROM {_db.Table("queued_jobs")}
            WHERE queue_name = @queueName
              AND dead_lettered_at IS NOT NULL;
            """;
        SqlServerDb.AddParameter(command, "@queueName", queueName);
        return (int)(await command.ExecuteScalarAsync(ct) ?? 0);
    }

    public async Task<IReadOnlyList<QueuedJob>> GetDeadLettersAsync(string? queueName = null, int take = 100, CancellationToken ct = default)
    {
        if (take <= 0)
            return Array.Empty<QueuedJob>();

        var result = new List<QueuedJob>();
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT TOP (@take) queued_job_id, queue_name, job_id, trigger_id, scheduled_fire_time, enqueued_at, available_at, priority, attempt_count, dead_lettered_at, dead_letter_reason
            FROM {_db.Table("queued_jobs")}
            WHERE dead_lettered_at IS NOT NULL
              AND (@queueName IS NULL OR queue_name = @queueName)
            ORDER BY dead_lettered_at DESC, queued_job_id DESC;
            """;
        SqlServerDb.AddParameter(command, "@take", take);
        SqlServerDb.AddParameter(command, "@queueName", queueName);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(new QueuedJob
            {
                QueuedJobId = (string)reader["queued_job_id"],
                QueueName = (string)reader["queue_name"],
                JobId = (string)reader["job_id"],
                TriggerId = (string)reader["trigger_id"],
                ScheduledFireTime = (DateTimeOffset)reader["scheduled_fire_time"],
                EnqueuedAt = (DateTimeOffset)reader["enqueued_at"],
                AvailableAt = (DateTimeOffset)reader["available_at"],
                Priority = (int)reader["priority"],
                AttemptCount = (int)reader["attempt_count"],
                DeadLetteredAt = reader["dead_lettered_at"] is DBNull ? null : (DateTimeOffset)reader["dead_lettered_at"],
                DeadLetterReason = reader["dead_letter_reason"] is DBNull ? null : (string)reader["dead_letter_reason"]
            });
        }

        return result;
    }

    public async Task<bool> RequeueDeadLetterAsync(string queuedJobId, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            UPDATE {_db.Table("queued_jobs")}
            SET dead_lettered_at = NULL,
                dead_letter_reason = NULL,
                available_at = @availableAt,
                attempt_count = attempt_count + 1
            WHERE queued_job_id = @queuedJobId
              AND dead_lettered_at IS NOT NULL;
            """;
        SqlServerDb.AddParameter(command, "@queuedJobId", queuedJobId);
        SqlServerDb.AddParameter(command, "@availableAt", DateTimeOffset.UtcNow);
        return await command.ExecuteNonQueryAsync(ct) > 0;
    }
}
