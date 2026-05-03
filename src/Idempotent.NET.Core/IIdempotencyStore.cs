namespace Idempotent;

/// <summary>
/// Abstraction over the backing store used to track idempotency state.
/// Implementations must be safe for concurrent use from multiple threads and, where
/// applicable, from multiple process instances.
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>
    /// Attempts to atomically create a new in-flight entry for <paramref name="key"/> with
    /// the supplied <paramref name="fp"/> fingerprint.
    /// </summary>
    /// <param name="key">The composite idempotency key.</param>
    /// <param name="fp">The fingerprint of the incoming request.</param>
    /// <param name="lease">
    /// How long the caller has exclusive in-flight ownership before the entry can be
    /// reclaimed by another node.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// A <see cref="ClaimResult"/> indicating whether the entry was newly claimed or already
    /// existed in some state.
    /// </returns>
    Task<ClaimResult> TryClaimAsync(
        IdempotencyKey key,
        RequestFingerprint fp,
        TimeSpan lease,
        CancellationToken ct);

    /// <summary>
    /// Retrieves the current entry for <paramref name="key"/>, or <see langword="null"/> if
    /// no entry exists.
    /// </summary>
    /// <param name="key">The composite idempotency key.</param>
    /// <param name="ct">Cancellation token.</param>
    Task<IdempotencyEntry?> GetAsync(IdempotencyKey key, CancellationToken ct);

    /// <summary>
    /// Extends the in-flight lease for <paramref name="key"/> by <paramref name="additionalLease"/>
    /// so that slow handlers do not lose ownership.
    /// </summary>
    /// <param name="key">The composite idempotency key.</param>
    /// <param name="additionalLease">Additional duration to add to the current lease.</param>
    /// <param name="ct">Cancellation token.</param>
    Task RenewLeaseAsync(IdempotencyKey key, TimeSpan additionalLease, CancellationToken ct);

    /// <summary>
    /// Marks the entry as completed and stores the <paramref name="response"/> snapshot.
    /// The entry will expire from the store after <paramref name="ttl"/>.
    /// </summary>
    /// <param name="key">The composite idempotency key.</param>
    /// <param name="response">The response to store for future replay.</param>
    /// <param name="ttl">How long the completed entry should remain in the store.</param>
    /// <param name="ct">Cancellation token.</param>
    Task CompleteAsync(
        IdempotencyKey key,
        CompletedResponse response,
        TimeSpan ttl,
        CancellationToken ct);

    /// <summary>
    /// Releases the in-flight claim on <paramref name="key"/> without marking it as
    /// completed.  Called when the handler throws an unrecoverable exception and the entry
    /// should not be replayed.
    /// </summary>
    /// <param name="key">The composite idempotency key.</param>
    /// <param name="ct">Cancellation token.</param>
    Task ReleaseAsync(IdempotencyKey key, CancellationToken ct);
}
