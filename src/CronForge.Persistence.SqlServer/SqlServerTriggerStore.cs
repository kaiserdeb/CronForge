using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.SqlServer;

internal sealed class SqlServerTriggerStore : ITriggerStore
{
    private readonly SqlServerDb _db;

    public SqlServerTriggerStore(SqlServerDb db)
    {
        _db = db;
    }

    public async Task<TriggerDefinition?> GetTriggerAsync(string triggerId, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT trigger_id, job_id, cron_expression, timezone_id, start_at, end_at, misfire_policy, next_fire_time, last_fire_time, state
            FROM {_db.Table("triggers")}
            WHERE trigger_id = @triggerId;
            """;
        SqlServerDb.AddParameter(command, "@triggerId", triggerId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return MapTrigger(reader);
    }

    public async Task<IReadOnlyList<TriggerDefinition>> GetTriggersForJobAsync(string jobId, CancellationToken ct = default)
    {
        var result = new List<TriggerDefinition>();
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT trigger_id, job_id, cron_expression, timezone_id, start_at, end_at, misfire_policy, next_fire_time, last_fire_time, state
            FROM {_db.Table("triggers")}
            WHERE job_id = @jobId;
            """;
        SqlServerDb.AddParameter(command, "@jobId", jobId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            result.Add(MapTrigger(reader));

        return result;
    }

    public async Task<IReadOnlyList<TriggerDefinition>> GetFireableTriggersAsync(DateTimeOffset ceiling, CancellationToken ct = default)
    {
        var result = new List<TriggerDefinition>();
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT trigger_id, job_id, cron_expression, timezone_id, start_at, end_at, misfire_policy, next_fire_time, last_fire_time, state
            FROM {_db.Table("triggers")}
            WHERE state = @stateActive AND next_fire_time IS NOT NULL AND next_fire_time <= @ceiling;
            """;
        SqlServerDb.AddParameter(command, "@stateActive", (int)TriggerState.Active);
        SqlServerDb.AddParameter(command, "@ceiling", ceiling);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            result.Add(MapTrigger(reader));

        return result;
    }

    public async Task SaveTriggerAsync(TriggerDefinition trigger, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            MERGE {_db.Table("triggers")} AS target
            USING (SELECT @triggerId AS trigger_id) AS source
            ON target.trigger_id = source.trigger_id
            WHEN MATCHED THEN
                UPDATE SET
                    job_id = @jobId,
                    cron_expression = @cronExpression,
                    timezone_id = @timeZoneId,
                    start_at = @startAt,
                    end_at = @endAt,
                    misfire_policy = @misfirePolicy,
                    next_fire_time = @nextFireTime,
                    last_fire_time = @lastFireTime,
                    state = @state
            WHEN NOT MATCHED THEN
                INSERT (trigger_id, job_id, cron_expression, timezone_id, start_at, end_at, misfire_policy, next_fire_time, last_fire_time, state)
                VALUES (@triggerId, @jobId, @cronExpression, @timeZoneId, @startAt, @endAt, @misfirePolicy, @nextFireTime, @lastFireTime, @state);
            """;
        AddParameters(command, trigger);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task DeleteTriggersForJobAsync(string jobId, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"DELETE FROM {_db.Table("triggers")} WHERE job_id = @jobId;";
        SqlServerDb.AddParameter(command, "@jobId", jobId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task UpdateTriggerStateAsync(string triggerId, TriggerState state, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"UPDATE {_db.Table("triggers")} SET state = @state WHERE trigger_id = @triggerId;";
        SqlServerDb.AddParameter(command, "@state", (int)state);
        SqlServerDb.AddParameter(command, "@triggerId", triggerId);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static void AddParameters(System.Data.Common.DbCommand command, TriggerDefinition trigger)
    {
        SqlServerDb.AddParameter(command, "@triggerId", trigger.TriggerId);
        SqlServerDb.AddParameter(command, "@jobId", trigger.JobId);
        SqlServerDb.AddParameter(command, "@cronExpression", trigger.CronExpression);
        SqlServerDb.AddParameter(command, "@timeZoneId", trigger.TimeZoneId);
        SqlServerDb.AddParameter(command, "@startAt", trigger.StartAt);
        SqlServerDb.AddParameter(command, "@endAt", trigger.EndAt);
        SqlServerDb.AddParameter(command, "@misfirePolicy", (int)trigger.MisfirePolicy);
        SqlServerDb.AddParameter(command, "@nextFireTime", trigger.NextFireTime);
        SqlServerDb.AddParameter(command, "@lastFireTime", trigger.LastFireTime);
        SqlServerDb.AddParameter(command, "@state", (int)trigger.State);
    }

    private static TriggerDefinition MapTrigger(System.Data.Common.DbDataReader reader) => new()
    {
        TriggerId = (string)reader["trigger_id"],
        JobId = (string)reader["job_id"],
        CronExpression = (string)reader["cron_expression"],
        TimeZoneId = reader["timezone_id"] as string,
        StartAt = reader["start_at"] as DateTimeOffset?,
        EndAt = reader["end_at"] as DateTimeOffset?,
        MisfirePolicy = (MisfirePolicy)(int)reader["misfire_policy"],
        NextFireTime = reader["next_fire_time"] as DateTimeOffset?,
        LastFireTime = reader["last_fire_time"] as DateTimeOffset?,
        State = (TriggerState)(int)reader["state"]
    };
}
