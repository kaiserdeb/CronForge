using Microsoft.Extensions.Hosting;

namespace CronForge.Persistence.PostgreSql;

internal sealed class PostgreSqlSchemaHostedService : IHostedService
{
    private readonly PostgreSqlDb _db;
    private readonly PostgreSqlPersistenceOptions _options;

    public PostgreSqlSchemaHostedService(PostgreSqlDb db, PostgreSqlPersistenceOptions options)
    {
        _db = db;
        _options = options;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_options.EnsureSchemaOnStartup)
            return;

        await using var connection = _db.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await PostgreSqlMigrationRunner.RunAsync(connection, _options.Schema, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
