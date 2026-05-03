namespace Idempotent;

/// <summary>
/// Determines how the middleware treats a previously completed request whose response
/// indicated an error (i.e. a non-2xx HTTP status code).
/// </summary>
public enum FailureReplayPolicy
{
    /// <summary>
    /// Replay the stored failure response to the client without re-executing the handler.
    /// </summary>
    ReplayFailure,

    /// <summary>
    /// Treat the stored entry as if it never completed and re-execute the handler.
    /// </summary>
    RetryFailure,
}
