using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.PostgreSql;

internal sealed class PostgreSqlJobStore : IJobStore
{
    private readonly PostgreSqlDb _db;

    public PostgreSqlJobStore(PostgreSqlDb db)
    {
        _db = db;
    }

    public async Task<JobDefinition?> GetJobAsync(string jobId, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT job_id, job_name, job_type, description, allow_concurrent, queue_name, max_retry_count,
                   retry_initial_delay_ticks, timeout_ticks, method_name, job_data, enabled, created_at
            FROM {_db.Table("jobs")}
            WHERE job_id = @jobId;
            """;
        PostgreSqlDb.AddParameter(command, "@jobId", jobId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return MapJob(reader);
    }

    public async Task<IReadOnlyList<JobDefinition>> GetAllJobsAsync(CancellationToken ct = default)
    {
        var result = new List<JobDefinition>();
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT job_id, job_name, job_type, description, allow_concurrent, queue_name, max_retry_count,
                   retry_initial_delay_ticks, timeout_ticks, method_name, job_data, enabled, created_at
            FROM {_db.Table("jobs")};
            """;
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            result.Add(MapJob(reader));

        return result;
    }

    public async Task SaveJobAsync(JobDefinition job, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            INSERT INTO {_db.Table("jobs")}
                (job_id, job_name, job_type, description, allow_concurrent, queue_name, max_retry_count,
                 retry_initial_delay_ticks, timeout_ticks, method_name, job_data, enabled, created_at)
            VALUES
                (@jobId, @jobName, @jobType, @description, @allowConcurrent, @queueName, @maxRetryCount,
                 @retryInitialDelayTicks, @timeoutTicks, @methodName, @jobData, @enabled, @createdAt)
            ON CONFLICT (job_id) DO UPDATE SET
                job_name = EXCLUDED.job_name,
                job_type = EXCLUDED.job_type,
                description = EXCLUDED.description,
                allow_concurrent = EXCLUDED.allow_concurrent,
                queue_name = EXCLUDED.queue_name,
                max_retry_count = EXCLUDED.max_retry_count,
                retry_initial_delay_ticks = EXCLUDED.retry_initial_delay_ticks,
                timeout_ticks = EXCLUDED.timeout_ticks,
                method_name = EXCLUDED.method_name,
                job_data = EXCLUDED.job_data,
                enabled = EXCLUDED.enabled,
                created_at = EXCLUDED.created_at;
            """;
        AddJobParameters(command, job);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task DeleteJobAsync(string jobId, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"DELETE FROM {_db.Table("jobs")} WHERE job_id = @jobId;";
        PostgreSqlDb.AddParameter(command, "@jobId", jobId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> JobExistsAsync(string jobId, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(1) FROM {_db.Table("jobs")} WHERE job_id = @jobId;";
        PostgreSqlDb.AddParameter(command, "@jobId", jobId);
        var count = Convert.ToInt32(await command.ExecuteScalarAsync(ct) ?? 0);
        return count > 0;
    }

    private static void AddJobParameters(System.Data.Common.DbCommand command, JobDefinition job)
    {
        PostgreSqlDb.AddParameter(command, "@jobId", job.JobId);
        PostgreSqlDb.AddParameter(command, "@jobName", job.JobName);
        PostgreSqlDb.AddParameter(command, "@jobType", job.JobTypeAssemblyQualifiedName);
        PostgreSqlDb.AddParameter(command, "@description", job.Description);
        PostgreSqlDb.AddParameter(command, "@allowConcurrent", job.AllowConcurrent);
        PostgreSqlDb.AddParameter(command, "@queueName", job.QueueName);
        PostgreSqlDb.AddParameter(command, "@maxRetryCount", job.MaxRetryCount);
        PostgreSqlDb.AddParameter(command, "@retryInitialDelayTicks", job.RetryInitialDelay?.Ticks);
        PostgreSqlDb.AddParameter(command, "@timeoutTicks", job.Timeout?.Ticks);
        PostgreSqlDb.AddParameter(command, "@methodName", job.MethodName);
        PostgreSqlDb.AddParameter(command, "@jobData", PostgreSqlDb.SerializeData(job.JobData));
        PostgreSqlDb.AddParameter(command, "@enabled", job.Enabled);
        PostgreSqlDb.AddParameter(command, "@createdAt", job.CreatedAt);
    }

    private static JobDefinition MapJob(System.Data.Common.DbDataReader reader)
    {
        var retryTicks = reader["retry_initial_delay_ticks"] as long?;
        var timeoutTicks = reader["timeout_ticks"] as long?;
        return new JobDefinition
        {
            JobId = (string)reader["job_id"],
            JobName = reader["job_name"] as string,
            JobTypeAssemblyQualifiedName = (string)reader["job_type"],
            Description = reader["description"] as string,
            AllowConcurrent = (bool)reader["allow_concurrent"],
            QueueName = reader["queue_name"] as string,
            MaxRetryCount = Convert.ToInt32(reader["max_retry_count"]),
            RetryInitialDelay = retryTicks.HasValue ? TimeSpan.FromTicks(retryTicks.Value) : null,
            Timeout = timeoutTicks.HasValue ? TimeSpan.FromTicks(timeoutTicks.Value) : null,
            MethodName = reader["method_name"] as string,
            JobData = PostgreSqlDb.DeserializeData(reader["job_data"] as string),
            Enabled = (bool)reader["enabled"],
            CreatedAt = (DateTimeOffset)reader["created_at"]
        };
    }
}
