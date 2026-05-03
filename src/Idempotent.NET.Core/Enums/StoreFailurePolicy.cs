namespace Idempotent;

/// <summary>
/// Determines how the middleware behaves when the idempotency store is unavailable or
/// throws an unexpected exception.
/// </summary>
public enum StoreFailurePolicy
{
    /// <summary>
    /// Return HTTP 503 Service Unavailable — the request is not forwarded to the handler.
    /// This is the safe default; it prevents duplicate execution at the cost of availability.
    /// </summary>
    FailClosed,

    /// <summary>
    /// Forward the request to the handler as if idempotency enforcement were disabled.
    /// Useful when the store is non-critical and availability is preferred over safety.
    /// </summary>
    FailOpen,
}
