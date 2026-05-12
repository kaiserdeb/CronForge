using System.Runtime.CompilerServices;
using CronForge.Abstractions.Configuration;
using CronForge.Abstractions.Messaging;
using Microsoft.Extensions.Options;

namespace CronForge.Persistence.PostgreSql;

internal sealed class PostgreSqlJobMessageChannel : IJobMessageChannel
{
    private const int PendingStatus = 0;
    private const int InProgressStatus = 1;
    private const int CompletedStatus = 2;
    private const int DeadLetterStatus = 3;

    private readonly PostgreSqlDb _db;
    private readonly PostgreSqlPersistenceOptions _options;
    private readonly CronForgeOptions _cronForgeOptions;

    public PostgreSqlJobMessageChannel(
        PostgreSqlDb db,
        PostgreSqlPersistenceOptions options,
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
        PostgreSqlDb.AddParameter(command, "@messageId", message.MessageId);
        PostgreSqlDb.AddParameter(command, "@jobId", message.JobId);
        PostgreSqlDb.AddParameter(command, "@jobTypeName", message.JobTypeName);
        PostgreSqlDb.AddParameter(command, "@methodName", message.MethodName);
        PostgreSqlDb.AddParameter(command, "@idempotencyKey", message.IdempotencyKey);
        PostgreSqlDb.AddParameter(command, "@payloadJson", PostgreSqlDb.SerializeData(message.Data));
        PostgreSqlDb.AddParameter(command, "@createdAt", message.CreatedAt);
        PostgreSqlDb.AddParameter(command, "@availableAt", message.CreatedAt);
        PostgreSqlDb.AddParameter(command, "@status", PendingStatus);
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

            INSERT INTO {_db.Table("message_inbox")} (message_id, processed_at, node_id)
            VALUES (@messageId, @completedAt, @nodeId)
            ON CONFLICT (message_id) DO NOTHING;
            """;
        PostgreSqlDb.AddParameter(command, "@status", CompletedStatus);
        PostgreSqlDb.AddParameter(command, "@completedAt", DateTimeOffset.UtcNow);
        PostgreSqlDb.AddParameter(command, "@messageId", message.MessageId);
        PostgreSqlDb.AddParameter(command, "@nodeId", _cronForgeOptions.NodeId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async ValueTask AbandonAsync(JobMessage message, string? reason = null, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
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
        PostgreSqlDb.AddParameter(command, "@maxAttempts", _options.MaxMessageDeliveryAttempts);
        PostgreSqlDb.AddParameter(command, "@deadLetterStatus", DeadLetterStatus);
        PostgreSqlDb.AddParameter(command, "@pendingStatus", PendingStatus);
        PostgreSqlDb.AddParameter(command, "@availableAt", DateTimeOffset.UtcNow.Add(_options.MessageRetryDelay));
        PostgreSqlDb.AddParameter(command, "@lastError", reason);
        PostgreSqlDb.AddParameter(command, "@messageId", message.MessageId);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<JobMessage?> TryClaimNextAsync(CancellationToken ct)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            WITH next_message AS (
                SELECT message_id
                FROM {_db.Table("job_messages")}
                WHERE status IN (@pendingStatus, @inProgressStatus)
                  AND available_at <= @now
                  AND (status = @pendingStatus OR locked_until IS NULL OR locked_until <= @now)
                ORDER BY created_at ASC, message_id ASC
                FOR UPDATE SKIP LOCKED
                LIMIT 1
            )
            UPDATE {_db.Table("job_messages")} messages
            SET status = @inProgressStatus,
                delivery_count = delivery_count + 1,
                locked_until = @lockedUntil,
                locked_by = @nodeId
            FROM next_message
            WHERE messages.message_id = next_message.message_id
            RETURNING messages.message_id, messages.job_id, messages.job_type_name, messages.method_name,
                      messages.idempotency_key, messages.payload_json, messages.created_at;
            """;
        PostgreSqlDb.AddParameter(command, "@pendingStatus", PendingStatus);
        PostgreSqlDb.AddParameter(command, "@inProgressStatus", InProgressStatus);
        PostgreSqlDb.AddParameter(command, "@now", DateTimeOffset.UtcNow);
        PostgreSqlDb.AddParameter(command, "@lockedUntil", DateTimeOffset.UtcNow.Add(_options.MessageVisibilityTimeout));
        PostgreSqlDb.AddParameter(command, "@nodeId", _cronForgeOptions.NodeId);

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
            Data = PostgreSqlDb.DeserializeData(reader["payload_json"] as string),
            CreatedAt = (DateTimeOffset)reader["created_at"]
        };
    }
}
