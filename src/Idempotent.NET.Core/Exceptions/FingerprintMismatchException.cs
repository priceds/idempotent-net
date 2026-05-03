namespace Idempotent;

/// <summary>
/// Thrown when an incoming request carries an idempotency key that already has a stored
/// entry but the request fingerprint does not match the one recorded when the entry was
/// first claimed.  This indicates the client re-used the same key with a different payload.
/// </summary>
public sealed class FingerprintMismatchException : IdempotencyException
{
    /// <summary>
    /// Gets the idempotency key whose fingerprint was mismatched.
    /// </summary>
    public IdempotencyKey Key { get; }

    /// <summary>
    /// Gets the fingerprint that was stored when the entry was first created.
    /// </summary>
    public RequestFingerprint StoredFingerprint { get; }

    /// <summary>
    /// Gets the fingerprint computed from the current incoming request.
    /// </summary>
    public RequestFingerprint IncomingFingerprint { get; }

    /// <summary>
    /// Initializes a new instance of <see cref="FingerprintMismatchException"/> with a
    /// default message.
    /// </summary>
    public FingerprintMismatchException()
        : base("A fingerprint mismatch was detected for the supplied idempotency key.")
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="FingerprintMismatchException"/> with the
    /// specified message.
    /// </summary>
    /// <param name="message">A human-readable description of the mismatch.</param>
    public FingerprintMismatchException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="FingerprintMismatchException"/> with the
    /// specified message and inner exception.
    /// </summary>
    /// <param name="message">A human-readable description of the mismatch.</param>
    /// <param name="innerException">The exception that caused this exception.</param>
    public FingerprintMismatchException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="FingerprintMismatchException"/> with full
    /// context about the mismatching fingerprints.
    /// </summary>
    /// <param name="key">The idempotency key involved in the mismatch.</param>
    /// <param name="storedFingerprint">The fingerprint on record.</param>
    /// <param name="incomingFingerprint">The fingerprint of the current request.</param>
    public FingerprintMismatchException(
        IdempotencyKey key,
        RequestFingerprint storedFingerprint,
        RequestFingerprint incomingFingerprint)
        : base(
            $"Fingerprint mismatch for idempotency key '{key.Value}': " +
            $"stored={storedFingerprint.ToHexString()}, " +
            $"incoming={incomingFingerprint.ToHexString()}.")
    {
        Key = key;
        StoredFingerprint = storedFingerprint;
        IncomingFingerprint = incomingFingerprint;
    }
}
