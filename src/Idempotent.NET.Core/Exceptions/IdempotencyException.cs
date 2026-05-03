namespace Idempotent;

/// <summary>
/// Base class for all exceptions thrown by the Idempotent.NET library.
/// </summary>
public class IdempotencyException : Exception
{
    /// <summary>
    /// Initializes a new instance of <see cref="IdempotencyException"/> with a default message.
    /// </summary>
    public IdempotencyException()
        : base("An idempotency error occurred.")
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="IdempotencyException"/> with the specified message.
    /// </summary>
    /// <param name="message">A human-readable description of the error.</param>
    public IdempotencyException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="IdempotencyException"/> with the specified message
    /// and inner exception.
    /// </summary>
    /// <param name="message">A human-readable description of the error.</param>
    /// <param name="innerException">The exception that caused this exception.</param>
    public IdempotencyException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
