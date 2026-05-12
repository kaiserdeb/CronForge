using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.SqlServer;

internal sealed class SqlServerExecutionStore : IExecutionStore
{
    private readonly SqlServerDb _db;

    public SqlServerExecutionStore(SqlServerDb db)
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
        SqlServerDb.AddParameter(command, "@executionId", execution.ExecutionId);
        SqlServerDb.AddParameter(command, "@jobId", execution.JobId);
        SqlServerDb.AddParameter(command, "@triggerId", execution.TriggerId);
        SqlServerDb.AddParameter(command, "@executionKey", execution.ExecutionKey);
        SqlServerDb.AddParameter(command, "@fencingToken", execution.FencingToken);
        SqlServerDb.AddParameter(command, "@status", (int)execution.Status);
        SqlServerDb.AddParameter(command, "@scheduledFireTime", execution.ScheduledFireTime);
        SqlServerDb.AddParameter(command, "@startedAt", execution.StartedAt);
        SqlServerDb.AddParameter(command, "@completedAt", execution.CompletedAt);
        SqlServerDb.AddParameter(command, "@errorMessage", execution.ErrorMessage);
        SqlServerDb.AddParameter(command, "@errorStackTrace", execution.ErrorStackTrace);
        SqlServerDb.AddParameter(command, "@retryCount", execution.RetryCount);
        SqlServerDb.AddParameter(command, "@nodeId", execution.NodeId);
        SqlServerDb.AddParameter(command, "@durationMs", execution.DurationMs);
        SqlServerDb.AddParameter(command, "@workingSetStartBytes", execution.WorkingSetStartBytes);
        SqlServerDb.AddParameter(command, "@workingSetEndBytes", execution.WorkingSetEndBytes);
        SqlServerDb.AddParameter(command, "@workingSetDeltaBytes", execution.WorkingSetDeltaBytes);
        SqlServerDb.AddParameter(command, "@managedHeapStartBytes", execution.ManagedHeapStartBytes);
        SqlServerDb.AddParameter(command, "@managedHeapEndBytes", execution.ManagedHeapEndBytes);
        SqlServerDb.AddParameter(command, "@managedHeapDeltaBytes", execution.ManagedHeapDeltaBytes);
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
        SqlServerDb.AddParameter(command, "@executionId", executionId);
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
            SELECT TOP (1) execution_id, job_id, trigger_id, execution_key, fencing_token, status, scheduled_fire_time, started_at, completed_at,
                   error_message, error_stack_trace, retry_count, node_id, duration_ms, working_set_start_bytes, working_set_end_bytes,
                   working_set_delta_bytes, managed_heap_start_bytes, managed_heap_end_bytes, managed_heap_delta_bytes
            FROM {_db.Table("executions")}
            WHERE execution_key = @executionKey
            ORDER BY scheduled_fire_time DESC, execution_id DESC;
            """;
        SqlServerDb.AddParameter(command, "@executionKey", executionKey);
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
        SqlServerDb.AddParameter(command, "@jobId", jobId);
        SqlServerDb.AddParameter(command, "@runningStatus", (int)ExecutionStatus.Running);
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
        SqlServerDb.AddParameter(command, "@jobId", jobId);
        SqlServerDb.AddParameter(command, "@runningStatus", (int)ExecutionStatus.Running);
        return (int)(await command.ExecuteScalarAsync(ct) ?? 0);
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
            SELECT TOP (@take) execution_id, job_id, trigger_id, execution_key, fencing_token, status, scheduled_fire_time, started_at, completed_at,
                   error_message, error_stack_trace, retry_count, node_id, duration_ms, working_set_start_bytes, working_set_end_bytes,
                   working_set_delta_bytes, managed_heap_start_bytes, managed_heap_end_bytes, managed_heap_delta_bytes
            FROM {_db.Table("executions")}
            ORDER BY COALESCE(started_at, scheduled_fire_time) DESC, execution_id DESC;
            """;
        SqlServerDb.AddParameter(command, "@take", take);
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
            DECLARE @result TABLE (token BIGINT);

            MERGE {_db.Table("job_fencing")} AS target
            USING (SELECT @jobId AS job_id) AS source
            ON target.job_id = source.job_id
            WHEN MATCHED THEN
                UPDATE SET last_fencing_token = target.last_fencing_token + 1
            WHEN NOT MATCHED THEN
                INSERT (job_id, last_fencing_token) VALUES (@jobId, 1)
            OUTPUT inserted.last_fencing_token INTO @result(token);

            SELECT TOP (1) token FROM @result;
            """;
        SqlServerDb.AddParameter(command, "@jobId", jobId);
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
        SqlServerDb.AddParameter(command, "@cutoff", cutoff);
        return await command.ExecuteNonQueryAsync(ct);
    }

    private async Task UpsertAsync(ExecutionRecord execution, CancellationToken ct)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            MERGE {_db.Table("executions")} AS target
            USING (SELECT @executionId AS execution_id) AS source
            ON target.execution_id = source.execution_id
            WHEN MATCHED THEN
                UPDATE SET
                    job_id = @jobId,
                    trigger_id = @triggerId,
                    execution_key = @executionKey,
                    fencing_token = @fencingToken,
                    status = @status,
                    scheduled_fire_time = @scheduledFireTime,
                    started_at = @startedAt,
                    completed_at = @completedAt,
                    error_message = @errorMessage,
                    error_stack_trace = @errorStackTrace,
                    retry_count = @retryCount,
                    node_id = @nodeId,
                    duration_ms = @durationMs,
                    working_set_start_bytes = @workingSetStartBytes,
                    working_set_end_bytes = @workingSetEndBytes,
                    working_set_delta_bytes = @workingSetDeltaBytes,
                    managed_heap_start_bytes = @managedHeapStartBytes,
                    managed_heap_end_bytes = @managedHeapEndBytes,
                    managed_heap_delta_bytes = @managedHeapDeltaBytes
            WHEN NOT MATCHED THEN
                INSERT (execution_id, job_id, trigger_id, execution_key, fencing_token, status, scheduled_fire_time, started_at, completed_at,
                        error_message, error_stack_trace, retry_count, node_id, duration_ms, working_set_start_bytes, working_set_end_bytes,
                        working_set_delta_bytes, managed_heap_start_bytes, managed_heap_end_bytes, managed_heap_delta_bytes)
                VALUES (@executionId, @jobId, @triggerId, @executionKey, @fencingToken, @status, @scheduledFireTime, @startedAt, @completedAt,
                        @errorMessage, @errorStackTrace, @retryCount, @nodeId, @durationMs, @workingSetStartBytes, @workingSetEndBytes,
                        @workingSetDeltaBytes, @managedHeapStartBytes, @managedHeapEndBytes, @managedHeapDeltaBytes);
            """;
        SqlServerDb.AddParameter(command, "@executionId", execution.ExecutionId);
        SqlServerDb.AddParameter(command, "@jobId", execution.JobId);
        SqlServerDb.AddParameter(command, "@triggerId", execution.TriggerId);
        SqlServerDb.AddParameter(command, "@executionKey", execution.ExecutionKey);
        SqlServerDb.AddParameter(command, "@fencingToken", execution.FencingToken);
        SqlServerDb.AddParameter(command, "@status", (int)execution.Status);
        SqlServerDb.AddParameter(command, "@scheduledFireTime", execution.ScheduledFireTime);
        SqlServerDb.AddParameter(command, "@startedAt", execution.StartedAt);
        SqlServerDb.AddParameter(command, "@completedAt", execution.CompletedAt);
        SqlServerDb.AddParameter(command, "@errorMessage", execution.ErrorMessage);
        SqlServerDb.AddParameter(command, "@errorStackTrace", execution.ErrorStackTrace);
        SqlServerDb.AddParameter(command, "@retryCount", execution.RetryCount);
        SqlServerDb.AddParameter(command, "@nodeId", execution.NodeId);
        SqlServerDb.AddParameter(command, "@durationMs", execution.DurationMs);
        SqlServerDb.AddParameter(command, "@workingSetStartBytes", execution.WorkingSetStartBytes);
        SqlServerDb.AddParameter(command, "@workingSetEndBytes", execution.WorkingSetEndBytes);
        SqlServerDb.AddParameter(command, "@workingSetDeltaBytes", execution.WorkingSetDeltaBytes);
        SqlServerDb.AddParameter(command, "@managedHeapStartBytes", execution.ManagedHeapStartBytes);
        SqlServerDb.AddParameter(command, "@managedHeapEndBytes", execution.ManagedHeapEndBytes);
        SqlServerDb.AddParameter(command, "@managedHeapDeltaBytes", execution.ManagedHeapDeltaBytes);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static ExecutionRecord MapExecution(System.Data.Common.DbDataReader reader) => new()
    {
        ExecutionId = (string)reader["execution_id"],
        JobId = (string)reader["job_id"],
        TriggerId = (string)reader["trigger_id"],
        ExecutionKey = reader["execution_key"] as string,
        FencingToken = Convert.ToInt64(reader["fencing_token"]),
        Status = (ExecutionStatus)(int)reader["status"],
        ScheduledFireTime = (DateTimeOffset)reader["scheduled_fire_time"],
        StartedAt = reader["started_at"] as DateTimeOffset?,
        CompletedAt = reader["completed_at"] as DateTimeOffset?,
        ErrorMessage = reader["error_message"] as string,
        ErrorStackTrace = reader["error_stack_trace"] as string,
        RetryCount = (int)reader["retry_count"],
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
