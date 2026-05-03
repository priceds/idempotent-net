using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using FsCheck;
using FsCheck.Xunit;
using Idempotent;
using Idempotent.Fingerprinting;
using Microsoft.Extensions.Primitives;

namespace Idempotent.Conformance;

public abstract partial class StoreConformanceTests<TStore>
{
    private static readonly JsonSerializerOptions CompactJsonOptions =
        new() { WriteIndented = false };

    private static readonly JsonSerializerOptions IndentedJsonOptions =
        new() { WriteIndented = true };

    /// <summary>
    /// P01: For any byte array body, the fingerprint computation is deterministic —
    /// the same inputs always produce the same fingerprint.
    /// </summary>
    [Property]
    public bool P01_AnyRandomBody_FingerprintIsDeterministic(byte[] body)
    {
        var safeBody = body ?? Array.Empty<byte>();
        var mem = new ReadOnlyMemory<byte>(safeBody);
        var emptyHeaders = Array.Empty<KeyValuePair<string, StringValues>>();
        var emptyStrings = Array.Empty<string>();

        var fp1 = FingerprintComputer.ComputeAsync(
            "POST", "/test", "scope",
            "application/octet-stream", mem,
            emptyStrings, emptyHeaders, emptyStrings,
            FingerprintMode.KeyAndBody,
            CancellationToken.None).AsTask().GetAwaiter().GetResult();

        var fp2 = FingerprintComputer.ComputeAsync(
            "POST", "/test", "scope",
            "application/octet-stream", mem,
            emptyStrings, emptyHeaders, emptyStrings,
            FingerprintMode.KeyAndBody,
            CancellationToken.None).AsTask().GetAwaiter().GetResult();

        return fp1.Sha256.AsSpan().SequenceEqual(fp2.Sha256.AsSpan());
    }

    /// <summary>
    /// P02: Semantically equal JSON objects produce the same fingerprint regardless of
    /// whitespace formatting.
    /// </summary>
    [Property]
    public bool P02_SemanticallyEqualJsonBodies_SameFingerprintRegardlessOfWhitespace(
        NonEmptyString[] keys)
    {
        if (keys == null || keys.Length == 0)
        {
            return true; // trivially pass for empty
        }

        var emptyHeaders = Array.Empty<KeyValuePair<string, StringValues>>();
        var emptyStrings = Array.Empty<string>();

        var dict = keys
            .Select((k, i) => (Key: k.Get, Value: i))
            .GroupBy(x => x.Key)
            .ToDictionary(g => g.Key, g => g.First().Value);

        var compact = JsonSerializer.Serialize(dict, CompactJsonOptions);
        var indented = JsonSerializer.Serialize(dict, IndentedJsonOptions);

        var compactBytes = new ReadOnlyMemory<byte>(Encoding.UTF8.GetBytes(compact));
        var indentedBytes = new ReadOnlyMemory<byte>(Encoding.UTF8.GetBytes(indented));

        var fp1 = FingerprintComputer.ComputeAsync(
            "POST", "/test", "scope", "application/json", compactBytes,
            emptyStrings, emptyHeaders, emptyStrings,
            FingerprintMode.KeyAndBody,
            CancellationToken.None).AsTask().GetAwaiter().GetResult();

        var fp2 = FingerprintComputer.ComputeAsync(
            "POST", "/test", "scope", "application/json", indentedBytes,
            emptyStrings, emptyHeaders, emptyStrings,
            FingerprintMode.KeyAndBody,
            CancellationToken.None).AsTask().GetAwaiter().GetResult();

        return fp1.Sha256.AsSpan().SequenceEqual(fp2.Sha256.AsSpan());
    }

    /// <summary>
    /// P03: Any two <see cref="IdempotencyKey"/> instances with different (Value, Scope)
    /// pairs produce different storage keys.
    /// </summary>
    [Property]
    public bool P03_DistinctKeys_IsolatedStoreEntries(string v1, string s1, string v2, string s2)
    {
        var safeV1 = v1 ?? string.Empty;
        var safeS1 = s1 ?? string.Empty;
        var safeV2 = v2 ?? string.Empty;
        var safeS2 = s2 ?? string.Empty;

        var key1 = new IdempotencyKey(safeV1, safeS1, "POST", "/test");
        var key2 = new IdempotencyKey(safeV2, safeS2, "POST", "/test");

        var sk1 = key1.ComputeStorageKey();
        var sk2 = key2.ComputeStorageKey();

        // Keys with same (value, scope) must yield the same storage key;
        // keys with different (value, scope) must yield different storage keys.
        var keysAreEqual = safeV1 == safeV2 && safeS1 == safeS2;
        return keysAreEqual ? sk1 == sk2 : sk1 != sk2;
    }
}
