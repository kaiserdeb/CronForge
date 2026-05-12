using System.Runtime.CompilerServices;
using CronForge.Abstractions.Configuration;
using CronForge.Abstractions.Messaging;
using Microsoft.Extensions.Options;

namespace CronForge.Persistence.SqlServer;

internal sealed class SqlServerJobMessageChannel : IJobMessageChannel
{
    private const int PendingStatus = 0;
    private const int InProgressStatus = 1;
    private const int CompletedStatus = 2;
    private const int DeadLetterStatus = 3;

    private readonly SqlServerDb _db;
    private readonly SqlServerPersistenceOptions _options;
    private readonly CronForgeOptions _cronForgeOptions;

    public SqlServerJobMessageChannel(
        SqlServerDb db,
        SqlServerPersistenceOptions options,
        IOptions<CronForgeOptions> cronForgeOptions)
    {
        _db = db;
        _options = options;
        _cronForgeOptions = cronForgeOptions.Value;
    }

    public async ValueTask PublishAsync(JobMessage message, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            INSERT INTO {_db.Table("job_messages")}
                (message_id, job_id, job_type_name, method_name, idempotency_key, payload_json, created_at, available_at, delivery_count, status)
            VALUES
                (@messageId, @jobId, @jobTypeName, @methodName, @idempotencyKey, @payloadJson, @createdAt, @availableAt, 0, @status);
            """;
        SqlServerDb.AddParameter(command, "@messageId", message.MessageId);
        SqlServerDb.AddParameter(command, "@jobId", message.JobId);
        SqlServerDb.AddParameter(command, "@jobTypeName", message.JobTypeName);
        SqlServerDb.AddParameter(command, "@methodName", message.MethodName);
        SqlServerDb.AddParameter(command, "@idempotencyKey", message.IdempotencyKey);
        SqlServerDb.AddParameter(command, "@payloadJson", SqlServerDb.SerializeData(message.Data));
        SqlServerDb.AddParameter(command, "@createdAt", message.CreatedAt);
        SqlServerDb.AddParameter(command, "@availableAt", message.CreatedAt);
        SqlServerDb.AddParameter(command, "@status", PendingStatus);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async IAsyncEnumerable<JobMessage> ConsumeAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        while (!ct.IsCancellationRequested)
        {
            var message = await TryClaimNextAsync(ct);
            if (message is not null)
            {
                yield return message;
                continue;
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                yield break;
            }
        }
    }

    public async ValueTask CompleteAsync(JobMessage message, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            UPDATE {_db.Table("job_messages")}
            SET status = @status,
                completed_at = @completedAt,
                locked_until = NULL,
                locked_by = NULL,
                last_error = NULL
            WHERE message_id = @messageId;

            IF NOT EXISTS (
                SELECT 1
                FROM {_db.Table("message_inbox")}
                WHERE message_id = @messageId
            )
            BEGIN
                INSERT INTO {_db.Table("message_inbox")} (message_id, processed_at, node_id)
                VALUES (@messageId, @completedAt, @nodeId);
            END;
            """;
        SqlServerDb.AddParameter(command, "@status", CompletedStatus);
        SqlServerDb.AddParameter(command, "@completedAt", DateTimeOffset.UtcNow);
        SqlServerDb.AddParameter(command, "@messageId", message.MessageId);
        SqlServerDb.AddParameter(command, "@nodeId", _cronForgeOptions.NodeId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async ValueTask AbandonAsync(JobMessage message, string? reason = null, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);

        var availableAt = DateTimeOffset.UtcNow.Add(_options.MessageRetryDelay);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            UPDATE {_db.Table("job_messages")}
            SET status = CASE WHEN delivery_count >= @maxAttempts THEN @deadLetterStatus ELSE @pendingStatus END,
                available_at = CASE WHEN delivery_count >= @maxAttempts THEN available_at ELSE @availableAt END,
                locked_until = NULL,
                locked_by = NULL,
                last_error = @lastError
            WHERE message_id = @messageId;
            """;
        SqlServerDb.AddParameter(command, "@maxAttempts", _options.MaxMessageDeliveryAttempts);
        SqlServerDb.AddParameter(command, "@deadLetterStatus", DeadLetterStatus);
        SqlServerDb.AddParameter(command, "@pendingStatus", PendingStatus);
        SqlServerDb.AddParameter(command, "@availableAt", availableAt);
        SqlServerDb.AddParameter(command, "@lastError", reason);
        SqlServerDb.AddParameter(command, "@messageId", message.MessageId);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<JobMessage?> TryClaimNextAsync(CancellationToken ct)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();

        var now = DateTimeOffset.UtcNow;
        var lockedUntil = now.Add(_options.MessageVisibilityTimeout);
        command.CommandText = $"""
            ;WITH cte AS (
                SELECT TOP (1) message_id
                FROM {_db.Table("job_messages")} WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE status IN (@pendingStatus, @inProgressStatus)
                  AND available_at <= @now
                  AND (status = @pendingStatus OR locked_until IS NULL OR locked_until <= @now)
                ORDER BY created_at ASC, message_id ASC
            )
            UPDATE messages
            SET status = @inProgressStatus,
                delivery_count = delivery_count + 1,
                locked_until = @lockedUntil,
                locked_by = @nodeId
            OUTPUT inserted.message_id, inserted.job_id, inserted.job_type_name, inserted.method_name,
                   inserted.idempotency_key, inserted.payload_json, inserted.created_at
            FROM {_db.Table("job_messages")} messages
            INNER JOIN cte ON cte.message_id = messages.message_id;
            """;
        SqlServerDb.AddParameter(command, "@pendingStatus", PendingStatus);
        SqlServerDb.AddParameter(command, "@inProgressStatus", InProgressStatus);
        SqlServerDb.AddParameter(command, "@now", now);
        SqlServerDb.AddParameter(command, "@lockedUntil", lockedUntil);
        SqlServerDb.AddParameter(command, "@nodeId", _cronForgeOptions.NodeId);

        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return new JobMessage
        {
            MessageId = (string)reader["message_id"],
            JobId = reader["job_id"] is DBNull ? null : (string)reader["job_id"],
            JobTypeName = reader["job_type_name"] is DBNull ? null : (string)reader["job_type_name"],
            MethodName = reader["method_name"] is DBNull ? null : (string)reader["method_name"],
            IdempotencyKey = reader["idempotency_key"] is DBNull ? null : (string)reader["idempotency_key"],
            Data = SqlServerDb.DeserializeData(reader["payload_json"] as string),
            CreatedAt = (DateTimeOffset)reader["created_at"]
        };
    }
}
