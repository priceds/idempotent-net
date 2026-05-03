using System.Diagnostics.CodeAnalysis;

namespace Idempotent;

/// <summary>
/// A serializable snapshot of an HTTP response that was produced by the request handler.
/// Stored by the <see cref="IIdempotencyStore"/> so that identical replayed requests can
/// receive the same response without re-executing the handler.
/// </summary>
public sealed class CompletedResponse
{
    /// <summary>
    /// Gets the HTTP status code of the response (e.g. 200, 201, 422).
    /// </summary>
    public int StatusCode { get; init; }

    /// <summary>
    /// Gets the response headers that should be forwarded to the client on replay.
    /// Sensitive headers listed in <see cref="IdempotencyOptions.SensitiveResponseHeaders"/>
    /// are stripped before storage.
    /// </summary>
    public IReadOnlyDictionary<string, string[]> Headers { get; init; } = default!;

    /// <summary>
    /// Gets the raw response body bytes.  May be empty if the response had no body or if
    /// <see cref="BodyTruncated"/> is <see langword="true"/>.
    /// </summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays",
        Justification = "The public surface contract explicitly specifies byte[] Body per §7.3 of the plan.")]
    public byte[] Body { get; init; } = Array.Empty<byte>();

    /// <summary>
    /// Gets the <c>Content-Type</c> header value of the original response.
    /// </summary>
    public string? ContentType { get; init; }

    /// <summary>
    /// Gets a value indicating whether the body was truncated because it exceeded
    /// <see cref="IdempotencyOptions.MaxBufferedResponseBytes"/>.
    /// When <see langword="true"/>, the stored <see cref="Body"/> is incomplete and the
    /// replay will omit the body, sending only the status code and headers.
    /// </summary>
    public bool BodyTruncated { get; init; }
}
