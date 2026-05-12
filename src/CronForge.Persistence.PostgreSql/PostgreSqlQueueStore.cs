using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.PostgreSql;

internal sealed class PostgreSqlQueueStore : IQueueStore
{
    private readonly PostgreSqlDb _db;

    public PostgreSqlQueueStore(PostgreSqlDb db)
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
        PostgreSqlDb.AddParameter(command, "@queuedJobId", job.QueuedJobId);
        PostgreSqlDb.AddParameter(command, "@queueName", queueName);
        PostgreSqlDb.AddParameter(command, "@jobId", job.JobId);
        PostgreSqlDb.AddParameter(command, "@triggerId", job.TriggerId);
        PostgreSqlDb.AddParameter(command, "@scheduledFireTime", job.ScheduledFireTime);
        PostgreSqlDb.AddParameter(command, "@enqueuedAt", job.EnqueuedAt);
        PostgreSqlDb.AddParameter(command, "@availableAt", job.AvailableAt);
        PostgreSqlDb.AddParameter(command, "@priority", job.Priority);
        PostgreSqlDb.AddParameter(command, "@attemptCount", job.AttemptCount);
        PostgreSqlDb.AddParameter(command, "@deadLetteredAt", job.DeadLetteredAt);
        PostgreSqlDb.AddParameter(command, "@deadLetterReason", job.DeadLetterReason);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<QueuedJob?> DequeueAsync(string queueName, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            DELETE FROM {_db.Table("queued_jobs")} q
            WHERE q.queued_job_id = (
                SELECT q2.queued_job_id
                FROM {_db.Table("queued_jobs")} q2
                WHERE q2.queue_name = @queueName
                  AND q2.dead_lettered_at IS NULL
                  AND q2.available_at <= @now
                ORDER BY q2.priority DESC, q2.available_at ASC, q2.enqueued_at ASC, q2.queued_job_id ASC
                FOR UPDATE SKIP LOCKED
                LIMIT 1
            )
            RETURNING q.queued_job_id, q.queue_name, q.job_id, q.trigger_id, q.scheduled_fire_time, q.enqueued_at, q.available_at, q.priority, q.attempt_count, q.dead_lettered_at, q.dead_letter_reason;
            """;
        PostgreSqlDb.AddParameter(command, "@queueName", queueName);
        PostgreSqlDb.AddParameter(command, "@now", DateTimeOffset.UtcNow);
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
            Priority = Convert.ToInt32(reader["priority"]),
            AttemptCount = Convert.ToInt32(reader["attempt_count"]),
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
        PostgreSqlDb.AddParameter(command, "@queueName", queueName);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct) ?? 0);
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
        PostgreSqlDb.AddParameter(command, "@queueName", queueName);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct) ?? 0);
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
            SELECT queued_job_id, queue_name, job_id, trigger_id, scheduled_fire_time, enqueued_at, available_at, priority, attempt_count, dead_lettered_at, dead_letter_reason
            FROM {_db.Table("queued_jobs")}
            WHERE dead_lettered_at IS NOT NULL
              AND (@queueName IS NULL OR queue_name = @queueName)
            ORDER BY dead_lettered_at DESC, queued_job_id DESC
            LIMIT @take;
            """;
        PostgreSqlDb.AddParameter(command, "@queueName", queueName);
        PostgreSqlDb.AddParameter(command, "@take", take);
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
                Priority = Convert.ToInt32(reader["priority"]),
                AttemptCount = Convert.ToInt32(reader["attempt_count"]),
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
        PostgreSqlDb.AddParameter(command, "@queuedJobId", queuedJobId);
        PostgreSqlDb.AddParameter(command, "@availableAt", DateTimeOffset.UtcNow);
        return await command.ExecuteNonQueryAsync(ct) > 0;
    }
}
