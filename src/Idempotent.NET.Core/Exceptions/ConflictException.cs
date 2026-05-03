namespace Idempotent;

/// <summary>
/// Thrown when a duplicate request arrives while the original is still in-flight and the
/// configured <see cref="ConflictPolicy"/> is <see cref="ConflictPolicy.Reject"/>, or when
/// the wait timeout configured by <see cref="IdempotencyOptions.ConflictWaitTimeout"/> expires
/// before the original request completes.
/// </summary>
public sealed class ConflictException : IdempotencyException
{
    /// <summary>
    /// Gets the idempotency key that is currently in-flight, or a default value if the
    /// exception was constructed without key context.
    /// </summary>
    public IdempotencyKey Key { get; }

    /// <summary>
    /// Initializes a new instance of <see cref="ConflictException"/> with a default message.
    /// </summary>
    public ConflictException()
        : base("A request with this idempotency key is already in-flight.")
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="ConflictException"/> with the specified
    /// message.
    /// </summary>
    /// <param name="message">A human-readable description of the conflict.</param>
    public ConflictException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="ConflictException"/> with the specified
    /// message and inner exception.
    /// </summary>
    /// <param name="message">A human-readable description of the conflict.</param>
    /// <param name="innerException">The exception that caused this exception.</param>
    public ConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="ConflictException"/> with the key that
    /// caused the conflict.
    /// </summary>
    /// <param name="key">The idempotency key involved in the conflict.</param>
    public ConflictException(IdempotencyKey key)
        : base($"A request with idempotency key '{key.Value}' is already in-flight.")
    {
        Key = key;
    }

    /// <summary>
    /// Initializes a new instance of <see cref="ConflictException"/> with a custom message
    /// and the key that caused the conflict.
    /// </summary>
    /// <param name="key">The idempotency key involved in the conflict.</param>
    /// <param name="message">A human-readable description of the conflict.</param>
    public ConflictException(IdempotencyKey key, string message)
        : base(message)
    {
        Key = key;
    }
}
