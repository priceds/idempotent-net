using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace Idempotent;

/// <summary>
/// Identifies a unique idempotent operation.  The storage key is derived from a SHA-256
/// hash of all four components so that the raw client-supplied value is never used directly
/// as a store key.
/// </summary>
/// <param name="Value">The raw idempotency key value supplied by the client.</param>
/// <param name="Scope">
/// The scope that owns this key, typically a user or tenant identifier derived from
/// <see cref="IdempotencyOptions.ScopeProvider"/>.
/// </param>
/// <param name="Method">The HTTP method of the request (upper-cased).</param>
/// <param name="Path">The request path (lower-cased, no query string).</param>
public readonly record struct IdempotencyKey(string Value, string Scope, string Method, string Path)
{
    /// <summary>
    /// Computes a deterministic, fixed-length storage key by hashing
    /// <c>Value + NUL + Scope + NUL + Method + NUL + Path</c> with SHA-256 and encoding
    /// the result as a lower-case hex string.
    /// </summary>
    /// <returns>A 64-character lower-case hex string suitable for use as a store key.</returns>
    [SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase",
        Justification = "Lower-case hex storage keys are the required format per §7.3 of the plan.")]
    public string ComputeStorageKey()
    {
        var input = $"{Value}\0{Scope}\0{Method}\0{Path}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
