using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace Idempotent;

/// <summary>
/// An immutable fingerprint of an HTTP request, stored as a SHA-256 byte array.
/// Used to detect clients that re-use the same idempotency key with a different payload.
/// </summary>
/// <param name="Sha256">The raw 32-byte SHA-256 digest.</param>
[SuppressMessage("Performance", "CA1819:Properties should not return arrays",
    Justification = "The public surface contract explicitly specifies byte[] Sha256 per §7.3 of the plan.")]
public readonly record struct RequestFingerprint(byte[] Sha256)
{
    /// <summary>
    /// Determines whether this fingerprint is equal to <paramref name="other"/> by
    /// performing a constant-time span comparison of the underlying byte arrays.
    /// </summary>
    /// <param name="other">The fingerprint to compare against.</param>
    /// <returns><see langword="true"/> if both fingerprints contain identical bytes.</returns>
    public bool Equals(RequestFingerprint other) =>
        Sha256.AsSpan().SequenceEqual(other.Sha256.AsSpan());

    /// <summary>
    /// Returns a hash code derived from the first four bytes of the SHA-256 digest.
    /// </summary>
    public override int GetHashCode() =>
        Sha256 is { Length: > 0 } ? BinaryPrimitives.ReadInt32BigEndian(Sha256) : 0;

    /// <summary>
    /// Returns the fingerprint as a lower-case hex string (64 characters).
    /// </summary>
    [SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase",
        Justification = "Lower-case hex is the required output format per §7.3 of the plan.")]
    public string ToHexString() => Convert.ToHexString(Sha256).ToLowerInvariant();
}
