using System.Collections.Concurrent;
using CronForge.DistributedLock.Abstractions;

namespace CronForge.Persistence.InMemory;

public sealed class InMemoryLockProvider : IDistributedLockProvider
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
                // Allow re-acquisition if expired
                if (existing.ExpiresAt < now)
                    return entry;
                return existing;
            });

        if (acquired.LockId == entry.LockId)
        {
            IDistributedLock @lock = new InMemoryLock(resource, entry.LockId, entry.ExpiresAt, this);
            return Task.FromResult<IDistributedLock?>(@lock);
        }

        return Task.FromResult<IDistributedLock?>(null);
    }

    internal bool TryRenew(string resource, string lockId, TimeSpan duration)
    {
        if (_locks.TryGetValue(resource, out var existing) && existing.LockId == lockId)
        {
            var renewed = new LockEntry(lockId, DateTimeOffset.UtcNow.Add(duration));
            return _locks.TryUpdate(resource, renewed, existing);
        }
        return false;
    }

    internal void Release(string resource, string lockId)
    {
        if (_locks.TryGetValue(resource, out var existing) && existing.LockId == lockId)
        {
            _locks.TryRemove(resource, out _);
        }
    }

    private record LockEntry(string LockId, DateTimeOffset ExpiresAt);

    private sealed class InMemoryLock : IDistributedLock
    {
        private readonly InMemoryLockProvider _provider;

        public string Resource { get; }
        public string LockId { get; }
        public DateTimeOffset ExpiresAt { get; }

        public InMemoryLock(string resource, string lockId, DateTimeOffset expiresAt, InMemoryLockProvider provider)
        {
            Resource = resource;
            LockId = lockId;
            ExpiresAt = expiresAt;
            _provider = provider;
        }

        public Task<bool> RenewAsync(TimeSpan duration, CancellationToken ct = default)
        {
            return Task.FromResult(_provider.TryRenew(Resource, LockId, duration));
        }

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
