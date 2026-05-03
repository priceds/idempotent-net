using System.Collections.Concurrent;
using Idempotent;

namespace Idempotent.Stores.Memory;

/// <summary>
/// An in-process, thread-safe <see cref="IIdempotencyStore"/> backed by a
/// <see cref="ConcurrentDictionary{TKey,TValue}"/>.
/// Intended for development, testing, and single-node deployments.
/// </summary>
public sealed class MemoryIdempotencyStore : IIdempotencyStore, IDisposable
{
    private readonly ConcurrentDictionary<string, IdempotencyEntry> _store = new(StringComparer.Ordinal);
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _claimLock = new(1, 1);
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of <see cref="MemoryIdempotencyStore"/> with the
    /// supplied <paramref name="timeProvider"/>.
    /// </summary>
    /// <param name="timeProvider">The time provider used for all timestamp operations.</param>
    public MemoryIdempotencyStore(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    /// <inheritdoc/>
    public async Task<ClaimResult> TryClaimAsync(
        IdempotencyKey key,
        RequestFingerprint fp,
        TimeSpan lease,
        CancellationToken ct)
    {
        await _claimLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var storageKey = key.ComputeStorageKey();
            var now = _timeProvider.GetUtcNow();

            if (_store.TryGetValue(storageKey, out var existing))
            {
                // Check if TTL has expired — treat as a brand-new entry
                if (existing.ExpiresAt < now)
                {
                    var newEntry = CreateInFlightEntry(fp, now, lease);
                    _store[storageKey] = newEntry;
                    return new ClaimResult(ClaimOutcome.Claimed, null);
                }

                // Entry exists and TTL is still valid
                if (existing.State == IdempotencyState.InFlight)
                {
                    // Check if the in-flight lease has expired — allow reclaim
                    if (existing.LeaseExpiresAt < now)
                    {
                        var newEntry = CreateInFlightEntry(fp, now, lease);
                        _store[storageKey] = newEntry;
                        return new ClaimResult(ClaimOutcome.Claimed, null);
                    }

                    // Lease is still valid — another worker owns this entry
                    return new ClaimResult(ClaimOutcome.AlreadyInFlight, existing);
                }

                // Entry is completed (CompletedSuccess or CompletedFailure)
                // Validate fingerprint
                if (!existing.Fingerprint.Equals(fp))
                {
                    return new ClaimResult(ClaimOutcome.FingerprintMismatch, existing);
                }

                return new ClaimResult(ClaimOutcome.AlreadyCompleted, existing);
            }
            else
            {
                // No existing entry — create a new InFlight entry
                var newEntry = CreateInFlightEntry(fp, now, lease);
                _store[storageKey] = newEntry;
                return new ClaimResult(ClaimOutcome.Claimed, null);
            }
        }
        finally
        {
            _claimLock.Release();
        }
    }

    /// <inheritdoc/>
    public Task<IdempotencyEntry?> GetAsync(IdempotencyKey key, CancellationToken ct)
    {
        var storageKey = key.ComputeStorageKey();
        if (_store.TryGetValue(storageKey, out var entry))
        {
            // Check if TTL expired
            if (entry.ExpiresAt < _timeProvider.GetUtcNow())
            {
                return Task.FromResult<IdempotencyEntry?>(null);
            }

            return Task.FromResult<IdempotencyEntry?>(entry);
        }

        return Task.FromResult<IdempotencyEntry?>(null);
    }

    /// <inheritdoc/>
    public Task RenewLeaseAsync(IdempotencyKey key, TimeSpan additionalLease, CancellationToken ct)
    {
        var storageKey = key.ComputeStorageKey();

        _store.AddOrUpdate(
            storageKey,
            _ => throw new StoreUnavailableException("Entry not found — cannot renew lease."),
            (_, existing) => new IdempotencyEntry
            {
                State = existing.State,
                Fingerprint = existing.Fingerprint,
                CreatedAt = existing.CreatedAt,
                CompletedAt = existing.CompletedAt,
                LeaseExpiresAt = existing.LeaseExpiresAt + additionalLease,
                ExpiresAt = existing.ExpiresAt,
                Response = existing.Response,
            });

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task CompleteAsync(
        IdempotencyKey key,
        CompletedResponse response,
        TimeSpan ttl,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(response);
        var storageKey = key.ComputeStorageKey();
        var now = _timeProvider.GetUtcNow();
        var state = response.StatusCode is >= 200 and < 300
            ? IdempotencyState.CompletedSuccess
            : IdempotencyState.CompletedFailure;

        _store.AddOrUpdate(
            storageKey,
            _ => throw new StoreUnavailableException("Entry not found — cannot complete."),
            (_, existing) => new IdempotencyEntry
            {
                State = state,
                Fingerprint = existing.Fingerprint,
                CreatedAt = existing.CreatedAt,
                CompletedAt = now,
                LeaseExpiresAt = existing.LeaseExpiresAt,
                ExpiresAt = now + ttl,
                Response = response,
            });

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task ReleaseAsync(IdempotencyKey key, CancellationToken ct)
    {
        _store.TryRemove(key.ComputeStorageKey(), out _);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Removes all entries whose TTL has expired. Called periodically by
    /// <see cref="MemoryStorePurger"/>.
    /// </summary>
    internal void PurgeExpired()
    {
        var now = _timeProvider.GetUtcNow();
        foreach (var kvp in _store)
        {
            if (kvp.Value.ExpiresAt < now)
            {
                _store.TryRemove(kvp.Key, out _);
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (!_disposed)
        {
            _claimLock.Dispose();
            _disposed = true;
        }
    }

    private static IdempotencyEntry CreateInFlightEntry(
        RequestFingerprint fp, DateTimeOffset now, TimeSpan lease)
    {
        return new IdempotencyEntry
        {
            State = IdempotencyState.InFlight,
            Fingerprint = fp,
            CreatedAt = now,
            LeaseExpiresAt = now + lease,
            // ExpiresAt for in-flight entries is set to a far-future value so GetAsync
            // does not prematurely treat them as expired.
            ExpiresAt = DateTimeOffset.MaxValue,
        };
    }
}
