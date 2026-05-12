using System.Text.RegularExpressions;

namespace CronForge.Persistence.PostgreSql;

public sealed class PostgreSqlPersistenceOptions
{
    private static readonly Regex SchemaRegex = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

    public string ConnectionString { get; set; } = string.Empty;
    public string Schema { get; set; } = "cronforge";
    public bool EnsureSchemaOnStartup { get; set; } = true;
    public bool UseDurableDispatch { get; set; } = true;
    public TimeSpan MessageVisibilityTimeout { get; set; } = TimeSpan.FromMinutes(5);
    public TimeSpan MessageRetryDelay { get; set; } = TimeSpan.FromSeconds(15);
    public int MaxMessageDeliveryAttempts { get; set; } = 5;

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString))
            throw new InvalidOperationException("PostgreSql persistence requires a non-empty connection string.");

        if (string.IsNullOrWhiteSpace(Schema) || !SchemaRegex.IsMatch(Schema))
            throw new InvalidOperationException("PostgreSql persistence schema must contain only letters, numbers, and underscores.");

        if (MessageVisibilityTimeout <= TimeSpan.Zero)
            throw new InvalidOperationException("PostgreSql durable dispatch requires a positive MessageVisibilityTimeout.");

        if (MessageRetryDelay < TimeSpan.Zero)
            throw new InvalidOperationException("PostgreSql durable dispatch requires a non-negative MessageRetryDelay.");

        if (MaxMessageDeliveryAttempts <= 0)
            throw new InvalidOperationException("PostgreSql durable dispatch requires MaxMessageDeliveryAttempts greater than zero.");
    }
}
