using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.SqlServer;

internal sealed class SqlServerLogStore : ILogStore
{
    private readonly SqlServerDb _db;

    public SqlServerLogStore(SqlServerDb db)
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
        SqlServerDb.AddParameter(command, "@logId", log.LogId);
        SqlServerDb.AddParameter(command, "@executionId", log.ExecutionId);
        SqlServerDb.AddParameter(command, "@message", log.Message);
        SqlServerDb.AddParameter(command, "@level", (int)log.Level);
        SqlServerDb.AddParameter(command, "@timestamp", log.Timestamp);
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
        SqlServerDb.AddParameter(command, "@executionId", executionId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(new ExecutionLog
            {
                LogId = (string)reader["log_id"],
                ExecutionId = (string)reader["execution_id"],
                Message = (string)reader["message"],
                Level = (ExecutionLogLevel)(int)reader["level"],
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
        SqlServerDb.AddParameter(command, "@cutoff", cutoff);
        return await command.ExecuteNonQueryAsync(ct);
    }
}
