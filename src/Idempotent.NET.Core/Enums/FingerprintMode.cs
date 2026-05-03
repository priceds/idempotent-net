namespace Idempotent;

/// <summary>
/// Controls which parts of the incoming request are included when computing the
/// <see cref="RequestFingerprint"/> that detects mutated replays.
/// </summary>
public enum FingerprintMode
{
    /// <summary>
    /// Fingerprint includes only the idempotency key, scope, HTTP method, and path.
    /// The request body is ignored.  Fastest option; use when the body is trusted or
    /// irrelevant.
    /// </summary>
    KeyOnly,

    /// <summary>
    /// Fingerprint includes the key/scope/method/path <em>and</em> a canonicalized hash
    /// of the request body.  Detects clients that re-use the same key with a different
    /// payload.  This is the default.
    /// </summary>
    KeyAndBody,

    /// <summary>
    /// Fingerprint includes everything in <see cref="KeyAndBody"/> plus the request
    /// headers listed in <see cref="IdempotencyOptions.IncludeHeadersInFingerprint"/>.
    /// </summary>
    KeyBodyAndHeaders,
}
