namespace Idempotent;

/// <summary>
/// Determines how the middleware behaves when a duplicate request arrives while the
/// original is still in-flight (i.e. the idempotency entry is in the
/// <see cref="IdempotencyState.InFlight"/> state).
/// </summary>
public enum ConflictPolicy
{
    /// <summary>
    /// Immediately return HTTP 409 Conflict to the caller.
    /// </summary>
    Reject,

    /// <summary>
    /// Block the duplicate request and wait up to
    /// <see cref="IdempotencyOptions.ConflictWaitTimeout"/> for the original to complete,
    /// then replay the response if it finished in time, otherwise return HTTP 409.
    /// </summary>
    Wait,
}
