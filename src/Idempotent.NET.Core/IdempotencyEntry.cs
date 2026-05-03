namespace Idempotent;

/// <summary>
/// Represents the persisted state of an idempotent request tracked by the
/// <see cref="IIdempotencyStore"/>.
/// </summary>
public sealed class IdempotencyEntry
{
    /// <summary>
    /// Gets the current lifecycle state of this entry.
    /// </summary>
    public IdempotencyState State { get; init; }

    /// <summary>
    /// Gets the fingerprint computed from the original request that created this entry.
    /// Subsequent requests with the same key are validated against this value.
    /// </summary>
    public RequestFingerprint Fingerprint { get; init; }

    /// <summary>
    /// Gets the point in time (UTC) at which this entry was first created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Gets the point in time (UTC) at which the request handler completed, or
    /// <see langword="null"/> if the entry has not yet completed.
    /// </summary>
    public DateTimeOffset? CompletedAt { get; init; }

    /// <summary>
    /// Gets the point in time (UTC) after which the in-flight lease may be stolen by
    /// another node if the original owner has not renewed it.
    /// </summary>
    public DateTimeOffset LeaseExpiresAt { get; init; }

    /// <summary>
    /// Gets the point in time (UTC) after which this entry will be automatically removed
    /// from the store.
    /// </summary>
    public DateTimeOffset ExpiresAt { get; init; }

    /// <summary>
    /// Gets the stored response to replay for duplicate requests, or <see langword="null"/>
    /// if the entry has not yet completed.
    /// </summary>
    public CompletedResponse? Response { get; init; }
}
