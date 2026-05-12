using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.PostgreSql;

internal sealed class PostgreSqlTriggerStore : ITriggerStore
{
    private readonly PostgreSqlDb _db;

    public PostgreSqlTriggerStore(PostgreSqlDb db)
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
        PostgreSqlDb.AddParameter(command, "@triggerId", triggerId);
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
        PostgreSqlDb.AddParameter(command, "@jobId", jobId);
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
        PostgreSqlDb.AddParameter(command, "@stateActive", (int)TriggerState.Active);
        PostgreSqlDb.AddParameter(command, "@ceiling", ceiling);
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
            INSERT INTO {_db.Table("triggers")}
                (trigger_id, job_id, cron_expression, timezone_id, start_at, end_at, misfire_policy, next_fire_time, last_fire_time, state)
            VALUES
                (@triggerId, @jobId, @cronExpression, @timeZoneId, @startAt, @endAt, @misfirePolicy, @nextFireTime, @lastFireTime, @state)
            ON CONFLICT (trigger_id) DO UPDATE SET
                job_id = EXCLUDED.job_id,
                cron_expression = EXCLUDED.cron_expression,
                timezone_id = EXCLUDED.timezone_id,
                start_at = EXCLUDED.start_at,
                end_at = EXCLUDED.end_at,
                misfire_policy = EXCLUDED.misfire_policy,
                next_fire_time = EXCLUDED.next_fire_time,
                last_fire_time = EXCLUDED.last_fire_time,
                state = EXCLUDED.state;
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
        PostgreSqlDb.AddParameter(command, "@jobId", jobId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task UpdateTriggerStateAsync(string triggerId, TriggerState state, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"UPDATE {_db.Table("triggers")} SET state = @state WHERE trigger_id = @triggerId;";
        PostgreSqlDb.AddParameter(command, "@state", (int)state);
        PostgreSqlDb.AddParameter(command, "@triggerId", triggerId);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static void AddParameters(System.Data.Common.DbCommand command, TriggerDefinition trigger)
    {
        PostgreSqlDb.AddParameter(command, "@triggerId", trigger.TriggerId);
        PostgreSqlDb.AddParameter(command, "@jobId", trigger.JobId);
        PostgreSqlDb.AddParameter(command, "@cronExpression", trigger.CronExpression);
        PostgreSqlDb.AddParameter(command, "@timeZoneId", trigger.TimeZoneId);
        PostgreSqlDb.AddParameter(command, "@startAt", trigger.StartAt);
        PostgreSqlDb.AddParameter(command, "@endAt", trigger.EndAt);
        PostgreSqlDb.AddParameter(command, "@misfirePolicy", (int)trigger.MisfirePolicy);
        PostgreSqlDb.AddParameter(command, "@nextFireTime", trigger.NextFireTime);
        PostgreSqlDb.AddParameter(command, "@lastFireTime", trigger.LastFireTime);
        PostgreSqlDb.AddParameter(command, "@state", (int)trigger.State);
    }

    private static TriggerDefinition MapTrigger(System.Data.Common.DbDataReader reader) => new()
    {
        TriggerId = (string)reader["trigger_id"],
        JobId = (string)reader["job_id"],
        CronExpression = (string)reader["cron_expression"],
        TimeZoneId = reader["timezone_id"] as string,
        StartAt = reader["start_at"] as DateTimeOffset?,
        EndAt = reader["end_at"] as DateTimeOffset?,
        MisfirePolicy = (MisfirePolicy)Convert.ToInt32(reader["misfire_policy"]),
        NextFireTime = reader["next_fire_time"] as DateTimeOffset?,
        LastFireTime = reader["last_fire_time"] as DateTimeOffset?,
        State = (TriggerState)Convert.ToInt32(reader["state"])
    };
}
