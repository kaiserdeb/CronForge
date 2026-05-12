using System.Data.Common;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace CronForge.Persistence.SqlServer;

internal sealed class SqlServerDb
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly SqlServerPersistenceOptions _options;

    public SqlServerDb(SqlServerPersistenceOptions options)
    {
        _options = options;
    }

    public SqlConnection CreateConnection() => new(_options.ConnectionString);

    public string Table(string name) => $"[{_options.Schema}].[{name}]";

    public static void AddParameter(DbCommand command, string name, object? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }

    public static string SerializeData(Dictionary<string, object?> data) =>
        JsonSerializer.Serialize(data, JsonOptions);

    public static Dictionary<string, object?> DeserializeData(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new Dictionary<string, object?>();

        return JsonSerializer.Deserialize<Dictionary<string, object?>>(json, JsonOptions)
            ?? new Dictionary<string, object?>();
    }
}
