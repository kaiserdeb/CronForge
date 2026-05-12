using System.Runtime.Loader;
using CronForge.Abstractions.Jobs;
using CronForge.Execution.Activation;
using Microsoft.Extensions.Logging;

namespace CronForge.Extensions.Hosting.Plugins;

public sealed class PluginLoader : IJobTypeResolver
{
    private readonly Dictionary<string, Type> _jobTypes = new();
    private readonly ILogger<PluginLoader> _logger;

    public PluginLoader(ILogger<PluginLoader> logger)
    {
        _logger = logger;
    }

    public void LoadPlugins(string pluginsPath)
    {
        // Resolve relative paths against the executable directory, not CWD.
        // Critical for Windows Services where CWD = C:\Windows\System32
        if (!Path.IsPathRooted(pluginsPath))
        {
            var exeDir = AppContext.BaseDirectory;
            pluginsPath = Path.Combine(exeDir, pluginsPath);
        }

        if (!Directory.Exists(pluginsPath))
        {
            _logger.LogWarning("Plugins path '{PluginsPath}' does not exist, skipping", pluginsPath);
            return;
        }

        var dllFiles = Directory.GetFiles(pluginsPath, "*.dll", SearchOption.AllDirectories);
        _logger.LogInformation("Scanning {Count} DLLs in '{PluginsPath}'", dllFiles.Length, pluginsPath);

        foreach (var dllPath in dllFiles)
        {
            try
            {
                var fullPath = Path.GetFullPath(dllPath);
                var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(fullPath);

                foreach (var type in assembly.GetExportedTypes())
                {
                    if (typeof(IJob).IsAssignableFrom(type) && !type.IsAbstract && !type.IsInterface)
                    {
                        _jobTypes[type.AssemblyQualifiedName!] = type;
                        _logger.LogInformation("Discovered job type: {TypeName} from {Assembly}",
                            type.FullName, assembly.GetName().Name);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to load plugin assembly: {DllPath}", dllPath);
            }
        }

        _logger.LogInformation("Plugin loading complete. {Count} job type(s) discovered", _jobTypes.Count);
    }

    public Type? ResolveType(string assemblyQualifiedName)
    {
        return _jobTypes.GetValueOrDefault(assemblyQualifiedName);
    }

    public IReadOnlyList<Type> GetDiscoveredJobTypes()
    {
        return _jobTypes.Values.ToList();
    }
}
