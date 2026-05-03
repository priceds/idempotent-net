namespace Idempotent;

/// <summary>
/// Describes the result of a <see cref="IIdempotencyStore.TryClaimAsync"/> call.
/// </summary>
public enum ClaimOutcome
{
    /// <summary>
    /// The store did not have an entry for this key; a new in-flight entry was created and
    /// ownership was granted to the caller.
    /// </summary>
    Claimed,

    /// <summary>
    /// An entry exists and its state is <see cref="IdempotencyState.InFlight"/>.  The
    /// caller does not own the entry.
    /// </summary>
    AlreadyInFlight,

    /// <summary>
    /// An entry exists and its state is <see cref="IdempotencyState.CompletedSuccess"/> or
    /// <see cref="IdempotencyState.CompletedFailure"/>.  The stored response can be replayed.
    /// </summary>
    AlreadyCompleted,

    /// <summary>
    /// An entry exists but the supplied <see cref="RequestFingerprint"/> does not match the
    /// one that was recorded when the entry was first created.
    /// </summary>
    FingerprintMismatch,
}
