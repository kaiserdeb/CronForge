using System.Collections.Concurrent;

namespace CronForge.DistributedLock.Abstractions;

/// <summary>
/// An in-process lock provider used as the default for single-node deployments.
/// </summary>
public sealed class NoOpDistributedLockProvider : IDistributedLockProvider
{
    private readonly ConcurrentDictionary<string, LockEntry> _locks = new();

    public Task<IDistributedLock?> TryAcquireAsync(string resource, TimeSpan duration, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var entry = new LockEntry(Guid.NewGuid().ToString("N"), now.Add(duration));

        var acquired = _locks.AddOrUpdate(resource,
            _ => entry,
            (_, existing) =>
            {
                if (existing.ExpiresAt < now)
                    return entry;
                return existing;
            });

        if (acquired.LockId != entry.LockId)
            return Task.FromResult<IDistributedLock?>(null);

        IDistributedLock @lock = new NoOpDistributedLock(resource, entry.LockId, entry.ExpiresAt, this);
        return Task.FromResult<IDistributedLock?>(@lock);
    }

    private bool TryRenew(string resource, string lockId, TimeSpan duration)
    {
        if (_locks.TryGetValue(resource, out var existing) && existing.LockId == lockId)
        {
            var renewed = new LockEntry(lockId, DateTimeOffset.UtcNow.Add(duration));
            return _locks.TryUpdate(resource, renewed, existing);
        }

        return false;
    }

    private void Release(string resource, string lockId)
    {
        if (_locks.TryGetValue(resource, out var existing) && existing.LockId == lockId)
        {
            _locks.TryRemove(resource, out _);
        }
    }

    private sealed record LockEntry(string LockId, DateTimeOffset ExpiresAt);

    private sealed class NoOpDistributedLock : IDistributedLock
    {
        private readonly NoOpDistributedLockProvider _provider;

        public string Resource { get; }
        public string LockId { get; }
        public DateTimeOffset ExpiresAt { get; }

        public NoOpDistributedLock(string resource, string lockId, DateTimeOffset expiresAt, NoOpDistributedLockProvider provider)
        {
            Resource = resource;
            LockId = lockId;
            ExpiresAt = expiresAt;
            _provider = provider;
        }

        public Task<bool> RenewAsync(TimeSpan duration, CancellationToken ct = default) =>
            Task.FromResult(_provider.TryRenew(Resource, LockId, duration));

        public Task ReleaseAsync(CancellationToken ct = default)
        {
            _provider.Release(Resource, LockId);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            _provider.Release(Resource, LockId);
            return ValueTask.CompletedTask;
        }
    }
}
