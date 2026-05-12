using CronForge.Abstractions.Models;
using CronForge.Persistence.Abstractions;

namespace CronForge.Persistence.SqlServer;

internal sealed class SqlServerJobStore : IJobStore
{
    private readonly SqlServerDb _db;

    public SqlServerJobStore(SqlServerDb db)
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
        SqlServerDb.AddParameter(command, "@jobId", jobId);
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
            MERGE {_db.Table("jobs")} AS target
            USING (SELECT @jobId AS job_id) AS source
            ON target.job_id = source.job_id
            WHEN MATCHED THEN
                UPDATE SET
                    job_name = @jobName,
                    job_type = @jobType,
                    description = @description,
                    allow_concurrent = @allowConcurrent,
                    queue_name = @queueName,
                    max_retry_count = @maxRetryCount,
                    retry_initial_delay_ticks = @retryInitialDelayTicks,
                    timeout_ticks = @timeoutTicks,
                    method_name = @methodName,
                    job_data = @jobData,
                    enabled = @enabled,
                    created_at = @createdAt
            WHEN NOT MATCHED THEN
                INSERT (job_id, job_name, job_type, description, allow_concurrent, queue_name, max_retry_count,
                        retry_initial_delay_ticks, timeout_ticks, method_name, job_data, enabled, created_at)
                VALUES (@jobId, @jobName, @jobType, @description, @allowConcurrent, @queueName, @maxRetryCount,
                        @retryInitialDelayTicks, @timeoutTicks, @methodName, @jobData, @enabled, @createdAt);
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
        SqlServerDb.AddParameter(command, "@jobId", jobId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> JobExistsAsync(string jobId, CancellationToken ct = default)
    {
        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(1) FROM {_db.Table("jobs")} WHERE job_id = @jobId;";
        SqlServerDb.AddParameter(command, "@jobId", jobId);
        var count = (int)(await command.ExecuteScalarAsync(ct) ?? 0);
        return count > 0;
    }

    private static void AddJobParameters(System.Data.Common.DbCommand command, JobDefinition job)
    {
        SqlServerDb.AddParameter(command, "@jobId", job.JobId);
        SqlServerDb.AddParameter(command, "@jobName", job.JobName);
        SqlServerDb.AddParameter(command, "@jobType", job.JobTypeAssemblyQualifiedName);
        SqlServerDb.AddParameter(command, "@description", job.Description);
        SqlServerDb.AddParameter(command, "@allowConcurrent", job.AllowConcurrent);
        SqlServerDb.AddParameter(command, "@queueName", job.QueueName);
        SqlServerDb.AddParameter(command, "@maxRetryCount", job.MaxRetryCount);
        SqlServerDb.AddParameter(command, "@retryInitialDelayTicks", job.RetryInitialDelay?.Ticks);
        SqlServerDb.AddParameter(command, "@timeoutTicks", job.Timeout?.Ticks);
        SqlServerDb.AddParameter(command, "@methodName", job.MethodName);
        SqlServerDb.AddParameter(command, "@jobData", SqlServerDb.SerializeData(job.JobData));
        SqlServerDb.AddParameter(command, "@enabled", job.Enabled);
        SqlServerDb.AddParameter(command, "@createdAt", job.CreatedAt);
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
            MaxRetryCount = (int)reader["max_retry_count"],
            RetryInitialDelay = retryTicks.HasValue ? TimeSpan.FromTicks(retryTicks.Value) : null,
            Timeout = timeoutTicks.HasValue ? TimeSpan.FromTicks(timeoutTicks.Value) : null,
            MethodName = reader["method_name"] as string,
            JobData = SqlServerDb.DeserializeData(reader["job_data"] as string),
            Enabled = (bool)reader["enabled"],
            CreatedAt = (DateTimeOffset)reader["created_at"]
        };
    }
}
