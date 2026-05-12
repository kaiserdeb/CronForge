namespace CronForge.DistributedLock.Abstractions;

public interface IDistributedLock : IAsyncDisposable
{
    string Resource { get; }
    string LockId { get; }
    DateTimeOffset ExpiresAt { get; }
    Task<bool> RenewAsync(TimeSpan duration, CancellationToken ct = default);
    Task ReleaseAsync(CancellationToken ct = default);
}
