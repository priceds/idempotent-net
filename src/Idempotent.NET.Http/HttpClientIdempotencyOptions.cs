namespace Idempotent.Http;

/// <summary>
/// Options that control how <see cref="IdempotencyKeyHandler"/> attaches idempotency keys
/// to outbound HTTP requests.
/// </summary>
public sealed class HttpClientIdempotencyOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether a new UUID key is auto-generated when no key
    /// is already present in the request.  On Polly retries (which reuse the same
    /// <see cref="HttpRequestMessage"/>), the previously stored key is reused automatically.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool AutoGenerateKeyOnRetry { get; set; } = true;

    /// <summary>
    /// Gets or sets the name of the HTTP header used to transmit the idempotency key.
    /// Defaults to <c>"Idempotency-Key"</c>.
    /// </summary>
    public string HeaderName { get; set; } = "Idempotency-Key";

    /// <summary>
    /// Gets or sets the set of HTTP methods for which the handler will inject the key.
    /// Defaults to <see cref="HttpMethod.Post"/> and <see cref="HttpMethod.Patch"/>.
    /// </summary>
    public IReadOnlySet<HttpMethod> ApplyToMethods { get; set; } =
        new HashSet<HttpMethod> { HttpMethod.Post, HttpMethod.Patch };
}
