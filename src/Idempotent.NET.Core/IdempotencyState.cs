namespace Idempotent;

/// <summary>
/// Represents the lifecycle state of an idempotency entry stored in the
/// <see cref="IIdempotencyStore"/>.
/// </summary>
public enum IdempotencyState
{
    /// <summary>
    /// The entry has been created but the request handler has not yet been invoked.
    /// This state is transient and should not normally be observed by callers.
    /// </summary>
    New,

    /// <summary>
    /// The request handler is currently executing.  Concurrent duplicate requests will
    /// encounter this state and be handled according to <see cref="ConflictPolicy"/>.
    /// </summary>
    InFlight,

    /// <summary>
    /// The request handler completed and returned a successful response (2xx).
    /// </summary>
    CompletedSuccess,

    /// <summary>
    /// The request handler completed and returned a failure response (non-2xx) or threw
    /// an unhandled exception.
    /// </summary>
    CompletedFailure,
}
