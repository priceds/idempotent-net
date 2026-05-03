namespace Idempotent.ProblemDetails;

/// <summary>Problem type URI slugs for idempotency errors.</summary>
public static class IdempotencyProblemTypes
{
    /// <summary>A request with the same key is already in flight.</summary>
    public const string ConflictInFlight = "idempotency-conflict-in-flight";

    /// <summary>The request body does not match the original request for this key.</summary>
    public const string FingerprintMismatch = "idempotency-fingerprint-mismatch";

    /// <summary>The Idempotency-Key header is required but was not provided.</summary>
    public const string KeyRequired = "idempotency-key-required";

    /// <summary>The Idempotency-Key header value is malformed.</summary>
    public const string KeyMalformed = "idempotency-key-malformed";

    /// <summary>The idempotency store is unavailable.</summary>
    public const string StoreUnavailable = "idempotency-store-unavailable";

    /// <summary>The request or response payload is too large to process idempotently.</summary>
    public const string PayloadTooLarge = "idempotency-payload-too-large";
}
