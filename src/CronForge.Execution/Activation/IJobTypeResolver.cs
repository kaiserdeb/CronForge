namespace CronForge.Execution.Activation;

/// <summary>
/// Resolves job types by assembly-qualified name. Used by plugin loaders
/// to make external types discoverable at runtime.
/// </summary>
public interface IJobTypeResolver
{
    Type? ResolveType(string assemblyQualifiedName);
}
