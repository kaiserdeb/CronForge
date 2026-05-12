using System.Diagnostics;
using CronForge.Persistence.PostgreSql;
using CronForge.Persistence.SqlServer;
using Microsoft.Data.SqlClient;
using Npgsql;

var argsList = args.ToList();
if (argsList.Count == 0)
{
    PrintHelp();
    return 1;
}

var command = argsList[0].ToLowerInvariant();
var commandArgs = argsList.Skip(1).ToArray();

try
{
    return command switch
    {
        "init" => await InitAsync(commandArgs),
        "doctor" => await DoctorAsync(commandArgs),
        "migrate" => await MigrateAsync(commandArgs),
        "help" => PrintHelpAndReturn(),
        "--help" => PrintHelpAndReturn(),
        "-h" => PrintHelpAndReturn(),
        _ => UnknownCommand(command)
    };
}
catch (Exception ex)
{
    Console.Error.WriteLine($"[error] {ex.Message}");
    return 2;
}

static int PrintHelpAndReturn()
{
    PrintHelp();
    return 0;
}

static int UnknownCommand(string command)
{
    Console.Error.WriteLine($"Unknown command '{command}'.");
    PrintHelp();
    return 1;
}

static void PrintHelp()
{
    Console.WriteLine("CronForge CLI");
    Console.WriteLine();
    Console.WriteLine("Commands:");
    Console.WriteLine("  init [path] [--provider <inmemory|sqlserver|postgres>]");
    Console.WriteLine("    Create base project folders, config files and starter snippets.");
    Console.WriteLine();
    Console.WriteLine("  doctor [path]");
    Console.WriteLine("    Validate local setup (dotnet, config file, plugin folder).");
    Console.WriteLine();
    Console.WriteLine("  migrate --provider <sqlserver|postgres> --connection <connectionString> [--schema <schema>]");
    Console.WriteLine("    Create or update CronForge schema in target database.");
}

static Task<int> InitAsync(string[] args)
{
    var root = args.Length > 0 ? Path.GetFullPath(args[0]) : Directory.GetCurrentDirectory();
    var provider = ReadOption(args, "--provider")?.ToLowerInvariant() ?? "inmemory";
    Directory.CreateDirectory(root);
    Directory.CreateDirectory(Path.Combine(root, "plugins"));
    Directory.CreateDirectory(Path.Combine(root, "logs"));

    var configPath = Path.Combine(root, "cronforge.json");
    if (!File.Exists(configPath))
    {
        File.WriteAllText(configPath, $$"""
{
  "CronForge": {
    "Provider": "{{GetProviderDisplayName(provider)}}",
    "PluginsPath": "./plugins",
    "PollingIntervalSeconds": 5,
    "MaxConcurrentJobs": 10
  }
}
""");
        Console.WriteLine($"Created {configPath}");
    }
    else
    {
        Console.WriteLine($"Skipped existing {configPath}");
    }

    var appsettingsPath = Path.Combine(root, "appsettings.json");
    if (!File.Exists(appsettingsPath))
    {
        File.WriteAllText(appsettingsPath, BuildAppSettings(provider));
        Console.WriteLine($"Created {appsettingsPath}");
    }
    else
    {
        Console.WriteLine($"Skipped existing {appsettingsPath}");
    }

    var snippetPath = Path.Combine(root, "Program.cs.sample");
    if (!File.Exists(snippetPath))
    {
        File.WriteAllText(snippetPath, BuildProgramSnippet(provider));
        Console.WriteLine($"Created {snippetPath}");
    }
    else
    {
        Console.WriteLine($"Skipped existing {snippetPath}");
    }

    var pluginsReadmePath = Path.Combine(root, "plugins", "README.md");
    if (!File.Exists(pluginsReadmePath))
    {
        File.WriteAllText(pluginsReadmePath, """
# Plugins folder

Drop compiled plugin DLLs here.

Recommended first step:
1. Build `examples/CronForge.ExamplePlugin`
2. Copy the output DLL into this folder
3. Start the host and open `/api/cronforge/dashboard`
""");
        Console.WriteLine($"Created {pluginsReadmePath}");
    }
    else
    {
        Console.WriteLine($"Skipped existing {pluginsReadmePath}");
    }

    Console.WriteLine($"Provider: {GetProviderDisplayName(provider)}");
    Console.WriteLine("Project initialized.");
    return Task.FromResult(0);
}

static Task<int> DoctorAsync(string[] args)
{
    var root = args.Length > 0 ? Path.GetFullPath(args[0]) : Directory.GetCurrentDirectory();
    var checks = new List<(string Name, bool Ok, string Detail)>();

    checks.Add(CheckDotnet());

    var configPath = Path.Combine(root, "cronforge.json");
    checks.Add((
        "cronforge.json",
        File.Exists(configPath),
        File.Exists(configPath) ? configPath : "Missing configuration file"
    ));

    var pluginsPath = Path.Combine(root, "plugins");
    checks.Add((
        "plugins folder",
        Directory.Exists(pluginsPath),
        Directory.Exists(pluginsPath) ? pluginsPath : "Missing plugins folder"
    ));

    var allOk = true;
    foreach (var check in checks)
    {
        Console.WriteLine($"{(check.Ok ? "[ok]" : "[fail]")} {check.Name} - {check.Detail}");
        if (!check.Ok)
            allOk = false;
    }

    return Task.FromResult(allOk ? 0 : 1);
}

static async Task<int> MigrateAsync(string[] args)
{
    var provider = ReadOption(args, "--provider");
    var connection = ReadOption(args, "--connection");
    var schema = ReadOption(args, "--schema") ?? "cronforge";

    if (string.IsNullOrWhiteSpace(provider))
        throw new InvalidOperationException("Missing required option --provider <sqlserver|postgres>.");
    if (string.IsNullOrWhiteSpace(connection))
        throw new InvalidOperationException("Missing required option --connection <connectionString>.");

    if (provider.Equals("sqlserver", StringComparison.OrdinalIgnoreCase))
    {
        await using var sql = new SqlConnection(connection);
        await sql.OpenAsync();
        var applied = await SqlServerMigrationRunner.RunAsync(sql, schema);
        Console.WriteLine($"Schema '{schema}' migrated on SQL Server. Applied {applied} migration(s).");
        return 0;
    }

    if (provider.Equals("postgres", StringComparison.OrdinalIgnoreCase) ||
        provider.Equals("postgresql", StringComparison.OrdinalIgnoreCase))
    {
        await using var pg = new NpgsqlConnection(connection);
        await pg.OpenAsync();
        var applied = await PostgreSqlMigrationRunner.RunAsync(pg, schema);
        Console.WriteLine($"Schema '{schema}' migrated on PostgreSQL. Applied {applied} migration(s).");
        return 0;
    }

    throw new InvalidOperationException("Unsupported provider. Use --provider sqlserver or --provider postgres.");
}

static string GetProviderDisplayName(string provider) => provider switch
{
    "sqlserver" => "SqlServer",
    "postgres" or "postgresql" => "PostgreSql",
    _ => "InMemory"
};

static string BuildAppSettings(string provider) => provider switch
{
    "sqlserver" => """
{
  "ConnectionStrings": {
    "CronForge": "Server=localhost;Database=CronForge;Trusted_Connection=True;TrustServerCertificate=True"
  },
  "CronForge": {
    "PluginsPath": "./plugins",
    "PollingIntervalSeconds": 5,
    "MaxConcurrentJobs": 10
  }
}
""",
    "postgres" or "postgresql" => """
{
  "ConnectionStrings": {
    "CronForge": "Host=localhost;Port=5432;Database=cronforge;Username=postgres;Password=postgres"
  },
  "CronForge": {
    "PluginsPath": "./plugins",
    "PollingIntervalSeconds": 5,
    "MaxConcurrentJobs": 10
  }
}
""",
    _ => """
{
  "CronForge": {
    "PluginsPath": "./plugins",
    "PollingIntervalSeconds": 5,
    "MaxConcurrentJobs": 10
  }
}
"""
};

static string BuildProgramSnippet(string provider) => provider switch
{
    "sqlserver" => """
using CronForge.Api;
using CronForge.Extensions.Hosting;
using CronForge.Persistence.SqlServer;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCronForgeSqlServerQuickStart(options =>
{
    options.ConnectionString = builder.Configuration.GetConnectionString("CronForge")!;
    options.Schema = "cronforge";
    options.UseDurableDispatch = true;
}, forge => forge.UsePlugins("./plugins"));

var app = builder.Build();
app.MapCronForgeApi();
await app.RunAsync();
""",
    "postgres" or "postgresql" => """
using CronForge.Api;
using CronForge.Extensions.Hosting;
using CronForge.Persistence.PostgreSql;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCronForgePostgreSqlQuickStart(options =>
{
    options.ConnectionString = builder.Configuration.GetConnectionString("CronForge")!;
    options.Schema = "cronforge";
    options.UseDurableDispatch = true;
}, forge => forge.UsePlugins("./plugins"));

var app = builder.Build();
app.MapCronForgeApi();
await app.RunAsync();
""",
    _ => """
using CronForge.Api;
using CronForge.Persistence.InMemory;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCronForgeInMemoryQuickStart(forge => forge.UsePlugins("./plugins"));

var app = builder.Build();
app.MapCronForgeApi();
await app.RunAsync();
"""
};

static (string Name, bool Ok, string Detail) CheckDotnet()
{
    try
    {
        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = "--version",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var process = Process.Start(psi);
        if (process is null)
            return ("dotnet SDK", false, "Unable to start dotnet process");

        process.WaitForExit(5000);
        var output = process.StandardOutput.ReadToEnd().Trim();
        return process.ExitCode == 0
            ? ("dotnet SDK", true, output)
            : ("dotnet SDK", false, process.StandardError.ReadToEnd().Trim());
    }
    catch (Exception ex)
    {
        return ("dotnet SDK", false, ex.Message);
    }
}

static string? ReadOption(string[] args, string key)
{
    for (var i = 0; i < args.Length; i++)
    {
        if (!args[i].Equals(key, StringComparison.OrdinalIgnoreCase))
            continue;

        if (i + 1 >= args.Length)
            return null;

        return args[i + 1];
    }

    return null;
}
