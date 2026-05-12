using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.PostgreSql;

internal sealed class PostgreSqlLogStore : ILogStore
{
    private readonly PostgreSqlDb _db;

    public PostgreSqlLogStore(PostgreSqlDb db)
    {
        _db = db;
    }

    public async Task AppendLogAsync(ExecutionLog log, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            INSERT INTO {_db.Table("execution_logs")} (log_id, execution_id, message, level, timestamp)
            VALUES (@logId, @executionId, @message, @level, @timestamp);
            """;
        PostgreSqlDb.AddParameter(command, "@logId", log.LogId);
        PostgreSqlDb.AddParameter(command, "@executionId", log.ExecutionId);
        PostgreSqlDb.AddParameter(command, "@message", log.Message);
        PostgreSqlDb.AddParameter(command, "@level", (int)log.Level);
        PostgreSqlDb.AddParameter(command, "@timestamp", log.Timestamp);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<ExecutionLog>> GetLogsForExecutionAsync(string executionId, CancellationToken ct = default)
    {
        var result = new List<ExecutionLog>();
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT log_id, execution_id, message, level, timestamp
            FROM {_db.Table("execution_logs")}
            WHERE execution_id = @executionId
            ORDER BY timestamp ASC;
            """;
        PostgreSqlDb.AddParameter(command, "@executionId", executionId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(new ExecutionLog
            {
                LogId = (string)reader["log_id"],
                ExecutionId = (string)reader["execution_id"],
                Message = (string)reader["message"],
                Level = (ExecutionLogLevel)Convert.ToInt32(reader["level"]),
                Timestamp = (DateTimeOffset)reader["timestamp"]
            });
        }

        return result;
    }

    public async Task<int> DeleteLogsOlderThanAsync(DateTimeOffset cutoff, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            DELETE FROM {_db.Table("execution_logs")}
            WHERE timestamp < @cutoff;
            """;
        PostgreSqlDb.AddParameter(command, "@cutoff", cutoff);
        return await command.ExecuteNonQueryAsync(ct);
    }
}
