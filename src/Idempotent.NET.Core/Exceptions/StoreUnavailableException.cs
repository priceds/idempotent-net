namespace Idempotent;

/// <summary>
/// Thrown when the <see cref="IIdempotencyStore"/> cannot be reached or returns an
/// unexpected error.  The middleware consults <see cref="IdempotencyOptions.StoreFailurePolicy"/>
/// to decide whether to surface this exception or fall back to pass-through behavior.
/// </summary>
public sealed class StoreUnavailableException : IdempotencyException
{
    /// <summary>
    /// Initializes a new instance of <see cref="StoreUnavailableException"/> with a default
    /// message.
    /// </summary>
    public StoreUnavailableException()
        : base("The idempotency store is unavailable.")
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="StoreUnavailableException"/> with the
    /// specified message.
    /// </summary>
    /// <param name="message">A human-readable description of the unavailability.</param>
    public StoreUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="StoreUnavailableException"/> with the
    /// specified message and inner exception.
    /// </summary>
    /// <param name="message">A human-readable description of the unavailability.</param>
    /// <param name="innerException">The underlying exception from the store.</param>
    public StoreUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
