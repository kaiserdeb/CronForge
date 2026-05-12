namespace CronForge.DistributedLock.Abstractions;

public interface IDistributedLockProvider
{
    Task<IDistributedLock?> TryAcquireAsync(string resource, TimeSpan duration, CancellationToken ct = default);
}
