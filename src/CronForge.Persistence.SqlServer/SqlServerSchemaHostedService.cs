using Microsoft.Extensions.Hosting;

namespace CronForge.Persistence.SqlServer;

internal sealed class SqlServerSchemaHostedService : IHostedService
{
    private readonly SqlServerDb _db;
    private readonly SqlServerPersistenceOptions _options;

    public SqlServerSchemaHostedService(SqlServerDb db, SqlServerPersistenceOptions options)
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
        await SqlServerMigrationRunner.RunAsync(connection, _options.Schema, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
