using System.Reflection;
using CronForge.Abstractions.Jobs;

namespace CronForge.Execution.Executor;

/// <summary>
/// Wraps an IJob instance to invoke a specific method by name instead of ExecuteAsync.
/// The target class must implement IJob. The method is resolved by reflection.
/// </summary>
internal sealed class DynamicMethodJob : IJob
{
    private readonly object _target;
    private readonly MethodInfo _method;

    public DynamicMethodJob(object target, MethodInfo method)
    {
        _target = target;
        _method = method;
    }

    public async Task ExecuteAsync(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        var parameters = _method.GetParameters();
        object? result;

        if (parameters.Length == 2
            && parameters[0].ParameterType == typeof(IJobExecutionContext)
            && parameters[1].ParameterType == typeof(CancellationToken))
        {
            // Task Method(IJobExecutionContext, CancellationToken)
            result = _method.Invoke(_target, [context, cancellationToken]);
        }
        else if (parameters.Length == 1 && parameters[0].ParameterType == typeof(CancellationToken))
        {
            // Task Method(CancellationToken)
            result = _method.Invoke(_target, [cancellationToken]);
        }
        else if (parameters.Length == 1 && parameters[0].ParameterType == typeof(IJobExecutionContext))
        {
            // Task Method(IJobExecutionContext)
            result = _method.Invoke(_target, [context]);
        }
        else if (parameters.Length == 0)
        {
            // Task Method() or void Method()
            result = _method.Invoke(_target, []);
        }
        else
        {
            throw new InvalidOperationException(
                $"Method '{_method.Name}' on '{_target.GetType().Name}' has an unsupported signature. " +
                "Supported: (IJobExecutionContext, CancellationToken), (CancellationToken), (IJobExecutionContext), ()");
        }

        // Await if the method returns a Task
        if (result is Task task)
        {
            await task;
        }
    }

    public static MethodInfo ResolveMethod(Type jobType, string methodName)
    {
        var method = jobType.GetMethod(methodName,
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);

        if (method is null)
        {
            throw new InvalidOperationException(
                $"Method '{methodName}' not found on type '{jobType.FullName}'. " +
                "The method must be a public instance method.");
        }

        return method;
    }
}
