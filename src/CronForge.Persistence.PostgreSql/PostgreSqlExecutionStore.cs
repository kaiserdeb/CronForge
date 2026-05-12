using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.PostgreSql;

internal sealed class PostgreSqlExecutionStore : IExecutionStore
{
    private readonly PostgreSqlDb _db;

    public PostgreSqlExecutionStore(PostgreSqlDb db)
    {
        _db = db;
    }

    public async Task SaveExecutionAsync(ExecutionRecord execution, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            INSERT INTO {_db.Table("executions")}
                (execution_id, job_id, trigger_id, execution_key, fencing_token, status, scheduled_fire_time, started_at, completed_at,
                 error_message, error_stack_trace, retry_count, node_id, duration_ms, working_set_start_bytes, working_set_end_bytes,
                 working_set_delta_bytes, managed_heap_start_bytes, managed_heap_end_bytes, managed_heap_delta_bytes)
            VALUES
                (@executionId, @jobId, @triggerId, @executionKey, @fencingToken, @status, @scheduledFireTime, @startedAt, @completedAt,
                 @errorMessage, @errorStackTrace, @retryCount, @nodeId, @durationMs, @workingSetStartBytes, @workingSetEndBytes,
                 @workingSetDeltaBytes, @managedHeapStartBytes, @managedHeapEndBytes, @managedHeapDeltaBytes);
            """;
        PostgreSqlDb.AddParameter(command, "@executionId", execution.ExecutionId);
        PostgreSqlDb.AddParameter(command, "@jobId", execution.JobId);
        PostgreSqlDb.AddParameter(command, "@triggerId", execution.TriggerId);
        PostgreSqlDb.AddParameter(command, "@executionKey", execution.ExecutionKey);
        PostgreSqlDb.AddParameter(command, "@fencingToken", execution.FencingToken);
        PostgreSqlDb.AddParameter(command, "@status", (int)execution.Status);
        PostgreSqlDb.AddParameter(command, "@scheduledFireTime", execution.ScheduledFireTime);
        PostgreSqlDb.AddParameter(command, "@startedAt", execution.StartedAt);
        PostgreSqlDb.AddParameter(command, "@completedAt", execution.CompletedAt);
        PostgreSqlDb.AddParameter(command, "@errorMessage", execution.ErrorMessage);
        PostgreSqlDb.AddParameter(command, "@errorStackTrace", execution.ErrorStackTrace);
        PostgreSqlDb.AddParameter(command, "@retryCount", execution.RetryCount);
        PostgreSqlDb.AddParameter(command, "@nodeId", execution.NodeId);
        PostgreSqlDb.AddParameter(command, "@durationMs", execution.DurationMs);
        PostgreSqlDb.AddParameter(command, "@workingSetStartBytes", execution.WorkingSetStartBytes);
        PostgreSqlDb.AddParameter(command, "@workingSetEndBytes", execution.WorkingSetEndBytes);
        PostgreSqlDb.AddParameter(command, "@workingSetDeltaBytes", execution.WorkingSetDeltaBytes);
        PostgreSqlDb.AddParameter(command, "@managedHeapStartBytes", execution.ManagedHeapStartBytes);
        PostgreSqlDb.AddParameter(command, "@managedHeapEndBytes", execution.ManagedHeapEndBytes);
        PostgreSqlDb.AddParameter(command, "@managedHeapDeltaBytes", execution.ManagedHeapDeltaBytes);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task UpdateExecutionAsync(ExecutionRecord execution, CancellationToken ct = default)
    {
        await UpsertAsync(execution, ct);
    }

    public async Task<ExecutionRecord?> GetExecutionAsync(string executionId, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT execution_id, job_id, trigger_id, execution_key, fencing_token, status, scheduled_fire_time, started_at, completed_at,
                   error_message, error_stack_trace, retry_count, node_id, duration_ms, working_set_start_bytes, working_set_end_bytes,
                   working_set_delta_bytes, managed_heap_start_bytes, managed_heap_end_bytes, managed_heap_delta_bytes
            FROM {_db.Table("executions")}
            WHERE execution_id = @executionId;
            """;
        PostgreSqlDb.AddParameter(command, "@executionId", executionId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return MapExecution(reader);
    }

    public async Task<ExecutionRecord?> GetExecutionByKeyAsync(string executionKey, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT execution_id, job_id, trigger_id, execution_key, fencing_token, status, scheduled_fire_time, started_at, completed_at,
                   error_message, error_stack_trace, retry_count, node_id, duration_ms, working_set_start_bytes, working_set_end_bytes,
                   working_set_delta_bytes, managed_heap_start_bytes, managed_heap_end_bytes, managed_heap_delta_bytes
            FROM {_db.Table("executions")}
            WHERE execution_key = @executionKey
            ORDER BY scheduled_fire_time DESC, execution_id DESC
            LIMIT 1;
            """;
        PostgreSqlDb.AddParameter(command, "@executionKey", executionKey);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return MapExecution(reader);
    }

    public async Task<IReadOnlyList<ExecutionRecord>> GetRunningExecutionsForJobAsync(string jobId, CancellationToken ct = default)
    {
        var result = new List<ExecutionRecord>();
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT execution_id, job_id, trigger_id, execution_key, fencing_token, status, scheduled_fire_time, started_at, completed_at,
                   error_message, error_stack_trace, retry_count, node_id, duration_ms, working_set_start_bytes, working_set_end_bytes,
                   working_set_delta_bytes, managed_heap_start_bytes, managed_heap_end_bytes, managed_heap_delta_bytes
            FROM {_db.Table("executions")}
            WHERE job_id = @jobId AND status = @runningStatus;
            """;
        PostgreSqlDb.AddParameter(command, "@jobId", jobId);
        PostgreSqlDb.AddParameter(command, "@runningStatus", (int)ExecutionStatus.Running);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            result.Add(MapExecution(reader));

        return result;
    }

    public async Task<int> CountRunningExecutionsForJobAsync(string jobId, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT COUNT(1)
            FROM {_db.Table("executions")}
            WHERE job_id = @jobId AND status = @runningStatus;
            """;
        PostgreSqlDb.AddParameter(command, "@jobId", jobId);
        PostgreSqlDb.AddParameter(command, "@runningStatus", (int)ExecutionStatus.Running);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct) ?? 0);
    }

    public async Task<IReadOnlyList<ExecutionRecord>> GetRecentExecutionsAsync(int take, CancellationToken ct = default)
    {
        if (take <= 0)
            return Array.Empty<ExecutionRecord>();

        var result = new List<ExecutionRecord>();
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT execution_id, job_id, trigger_id, execution_key, fencing_token, status, scheduled_fire_time, started_at, completed_at,
                   error_message, error_stack_trace, retry_count, node_id, duration_ms, working_set_start_bytes, working_set_end_bytes,
                   working_set_delta_bytes, managed_heap_start_bytes, managed_heap_end_bytes, managed_heap_delta_bytes
            FROM {_db.Table("executions")}
            ORDER BY COALESCE(started_at, scheduled_fire_time) DESC, execution_id DESC
            LIMIT @take;
            """;
        PostgreSqlDb.AddParameter(command, "@take", take);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            result.Add(MapExecution(reader));

        return result;
    }

    public async Task<long> GetNextFencingTokenAsync(string jobId, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            INSERT INTO {_db.Table("job_fencing")} (job_id, last_fencing_token)
            VALUES (@jobId, 1)
            ON CONFLICT (job_id) DO UPDATE
            SET last_fencing_token = {_db.Table("job_fencing")}.last_fencing_token + 1
            RETURNING last_fencing_token;
            """;
        PostgreSqlDb.AddParameter(command, "@jobId", jobId);
        var result = await command.ExecuteScalarAsync(ct);
        return Convert.ToInt64(result);
    }

    public async Task<int> DeleteExecutionsCompletedBeforeAsync(DateTimeOffset cutoff, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            DELETE FROM {_db.Table("executions")}
            WHERE COALESCE(completed_at, scheduled_fire_time) < @cutoff;
            """;
        PostgreSqlDb.AddParameter(command, "@cutoff", cutoff);
        return await command.ExecuteNonQueryAsync(ct);
    }

    private async Task UpsertAsync(ExecutionRecord execution, CancellationToken ct)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            INSERT INTO {_db.Table("executions")}
                (execution_id, job_id, trigger_id, execution_key, fencing_token, status, scheduled_fire_time, started_at, completed_at,
                 error_message, error_stack_trace, retry_count, node_id)
            VALUES
                (@executionId, @jobId, @triggerId, @executionKey, @fencingToken, @status, @scheduledFireTime, @startedAt, @completedAt,
                 @errorMessage, @errorStackTrace, @retryCount, @nodeId)
            ON CONFLICT (execution_id) DO UPDATE SET
                job_id = EXCLUDED.job_id,
                trigger_id = EXCLUDED.trigger_id,
                execution_key = EXCLUDED.execution_key,
                fencing_token = EXCLUDED.fencing_token,
                status = EXCLUDED.status,
                scheduled_fire_time = EXCLUDED.scheduled_fire_time,
                started_at = EXCLUDED.started_at,
                completed_at = EXCLUDED.completed_at,
                error_message = EXCLUDED.error_message,
                error_stack_trace = EXCLUDED.error_stack_trace,
                retry_count = EXCLUDED.retry_count,
                node_id = EXCLUDED.node_id,
                duration_ms = EXCLUDED.duration_ms,
                working_set_start_bytes = EXCLUDED.working_set_start_bytes,
                working_set_end_bytes = EXCLUDED.working_set_end_bytes,
                working_set_delta_bytes = EXCLUDED.working_set_delta_bytes,
                managed_heap_start_bytes = EXCLUDED.managed_heap_start_bytes,
                managed_heap_end_bytes = EXCLUDED.managed_heap_end_bytes,
                managed_heap_delta_bytes = EXCLUDED.managed_heap_delta_bytes;
            """;
        PostgreSqlDb.AddParameter(command, "@executionId", execution.ExecutionId);
        PostgreSqlDb.AddParameter(command, "@jobId", execution.JobId);
        PostgreSqlDb.AddParameter(command, "@triggerId", execution.TriggerId);
        PostgreSqlDb.AddParameter(command, "@executionKey", execution.ExecutionKey);
        PostgreSqlDb.AddParameter(command, "@fencingToken", execution.FencingToken);
        PostgreSqlDb.AddParameter(command, "@status", (int)execution.Status);
        PostgreSqlDb.AddParameter(command, "@scheduledFireTime", execution.ScheduledFireTime);
        PostgreSqlDb.AddParameter(command, "@startedAt", execution.StartedAt);
        PostgreSqlDb.AddParameter(command, "@completedAt", execution.CompletedAt);
        PostgreSqlDb.AddParameter(command, "@errorMessage", execution.ErrorMessage);
        PostgreSqlDb.AddParameter(command, "@errorStackTrace", execution.ErrorStackTrace);
        PostgreSqlDb.AddParameter(command, "@retryCount", execution.RetryCount);
        PostgreSqlDb.AddParameter(command, "@nodeId", execution.NodeId);
        PostgreSqlDb.AddParameter(command, "@durationMs", execution.DurationMs);
        PostgreSqlDb.AddParameter(command, "@workingSetStartBytes", execution.WorkingSetStartBytes);
        PostgreSqlDb.AddParameter(command, "@workingSetEndBytes", execution.WorkingSetEndBytes);
        PostgreSqlDb.AddParameter(command, "@workingSetDeltaBytes", execution.WorkingSetDeltaBytes);
        PostgreSqlDb.AddParameter(command, "@managedHeapStartBytes", execution.ManagedHeapStartBytes);
        PostgreSqlDb.AddParameter(command, "@managedHeapEndBytes", execution.ManagedHeapEndBytes);
        PostgreSqlDb.AddParameter(command, "@managedHeapDeltaBytes", execution.ManagedHeapDeltaBytes);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static ExecutionRecord MapExecution(System.Data.Common.DbDataReader reader) => new()
    {
        ExecutionId = (string)reader["execution_id"],
        JobId = (string)reader["job_id"],
        TriggerId = (string)reader["trigger_id"],
        ExecutionKey = reader["execution_key"] as string,
        FencingToken = Convert.ToInt64(reader["fencing_token"]),
        Status = (ExecutionStatus)Convert.ToInt32(reader["status"]),
        ScheduledFireTime = (DateTimeOffset)reader["scheduled_fire_time"],
        StartedAt = reader["started_at"] as DateTimeOffset?,
        CompletedAt = reader["completed_at"] as DateTimeOffset?,
        ErrorMessage = reader["error_message"] as string,
        ErrorStackTrace = reader["error_stack_trace"] as string,
        RetryCount = Convert.ToInt32(reader["retry_count"]),
        NodeId = reader["node_id"] as string,
        DurationMs = reader["duration_ms"] is DBNull ? null : Convert.ToDouble(reader["duration_ms"]),
        WorkingSetStartBytes = reader["working_set_start_bytes"] is DBNull ? null : Convert.ToInt64(reader["working_set_start_bytes"]),
        WorkingSetEndBytes = reader["working_set_end_bytes"] is DBNull ? null : Convert.ToInt64(reader["working_set_end_bytes"]),
        WorkingSetDeltaBytes = reader["working_set_delta_bytes"] is DBNull ? null : Convert.ToInt64(reader["working_set_delta_bytes"]),
        ManagedHeapStartBytes = reader["managed_heap_start_bytes"] is DBNull ? null : Convert.ToInt64(reader["managed_heap_start_bytes"]),
        ManagedHeapEndBytes = reader["managed_heap_end_bytes"] is DBNull ? null : Convert.ToInt64(reader["managed_heap_end_bytes"]),
        ManagedHeapDeltaBytes = reader["managed_heap_delta_bytes"] is DBNull ? null : Convert.ToInt64(reader["managed_heap_delta_bytes"])
    };
}
