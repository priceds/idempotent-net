using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;

namespace Idempotent.Fingerprinting;

/// <summary>
/// Computes a <see cref="RequestFingerprint"/> from the components of an HTTP request.
/// The algorithm follows §9 of the Idempotent.NET specification.
/// </summary>
public static class FingerprintComputer
{
    /// <summary>
    /// Asynchronously computes a <see cref="RequestFingerprint"/> for the supplied request
    /// components.
    /// </summary>
    /// <param name="method">HTTP method, upper-cased (e.g. <c>"POST"</c>).</param>
    /// <param name="path">Request path, lower-cased, without query string.</param>
    /// <param name="scope">Scope string derived from <see cref="IdempotencyOptions.ScopeProvider"/>.</param>
    /// <param name="contentType">Value of the <c>Content-Type</c> header, or <see langword="null"/>.</param>
    /// <param name="body">Raw request body bytes, capped at <see cref="IdempotencyOptions.MaxFingerprintBytes"/>.</param>
    /// <param name="includeHeaders">
    /// Header names whose values should be incorporated into the fingerprint.
    /// Only consulted when <paramref name="mode"/> is <see cref="FingerprintMode.KeyBodyAndHeaders"/>.
    /// </param>
    /// <param name="requestHeaders">All request headers, used to look up <paramref name="includeHeaders"/>.</param>
    /// <param name="excludeBodyFields">JSON field names to strip before fingerprinting the body.</param>
    /// <param name="mode">Controls which request parts are included in the fingerprint.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The computed <see cref="RequestFingerprint"/>.</returns>
    public static async ValueTask<RequestFingerprint> ComputeAsync(
        string method,
        string path,
        string scope,
        string? contentType,
        ReadOnlyMemory<byte> body,
        IEnumerable<string> includeHeaders,
        IEnumerable<KeyValuePair<string, StringValues>> requestHeaders,
        IList<string> excludeBodyFields,
        FingerprintMode mode,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(includeHeaders);
        ArgumentNullException.ThrowIfNull(requestHeaders);

        if (mode == FingerprintMode.KeyOnly)
        {
            return ComputeKeyOnly(method, path, scope);
        }

        var canonicalBody = await ComputeCanonicalBodyAsync(
            contentType, body, excludeBodyFields, ct).ConfigureAwait(false);

        var headerSection = string.Empty;
        if (mode == FingerprintMode.KeyBodyAndHeaders)
        {
            headerSection = BuildHeaderSection(includeHeaders, requestHeaders);
        }

        return ComputeFullHash(method, path, scope, contentType ?? string.Empty, headerSection, canonicalBody);
    }

    private static RequestFingerprint ComputeKeyOnly(string method, string path, string scope)
    {
        var input = $"{method}|{path}|{scope}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return new RequestFingerprint(hash);
    }

    private static async ValueTask<byte[]> ComputeCanonicalBodyAsync(
        string? contentType,
        ReadOnlyMemory<byte> body,
        IList<string> excludeBodyFields,
        CancellationToken ct)
    {
        var mediaType = ParseMediaType(contentType);

        if (string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase))
        {
            if (body.IsEmpty)
            {
                return Array.Empty<byte>();
            }

            try
            {
                return JsonCanonicalizer.Canonicalize(body, excludeBodyFields);
            }
            catch (System.Text.Json.JsonException)
            {
                // If the body is not valid JSON fall through to raw bytes.
                return body.ToArray();
            }
        }

        if (string.Equals(mediaType, "application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase))
        {
            return CanonicalizeFormEncoded(Encoding.UTF8.GetString(body.Span));
        }

        if (mediaType is not null && mediaType.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase))
        {
            var boundary = ParseBoundary(contentType);
            if (boundary is not null)
            {
                return await CanonicalizeMultipartAsync(body, boundary, ct).ConfigureAwait(false);
            }
        }

        return body.ToArray();
    }

    private static byte[] CanonicalizeFormEncoded(string text)
    {
        var pairs = new List<KeyValuePair<string, string>>();

        foreach (var segment in text.Split('&', StringSplitOptions.None))
        {
            var eqIdx = segment.IndexOf('=', StringComparison.Ordinal);
            if (eqIdx >= 0)
            {
                var k = Uri.UnescapeDataString(segment[..eqIdx]);
                var v = Uri.UnescapeDataString(segment[(eqIdx + 1)..]);
                pairs.Add(new KeyValuePair<string, string>(k, v));
            }
            else
            {
                pairs.Add(new KeyValuePair<string, string>(Uri.UnescapeDataString(segment), string.Empty));
            }
        }

        pairs.Sort(static (a, b) => string.CompareOrdinal(a.Key, b.Key));

        var sb = new StringBuilder();
        for (var i = 0; i < pairs.Count; i++)
        {
            if (i > 0)
            {
                sb.Append('&');
            }

            sb.Append(Uri.EscapeDataString(pairs[i].Key));
            sb.Append('=');
            sb.Append(Uri.EscapeDataString(pairs[i].Value));
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static async Task<byte[]> CanonicalizeMultipartAsync(
        ReadOnlyMemory<byte> body,
        string boundary,
        CancellationToken ct)
    {
        using var stream = new MemoryStream(body.ToArray());
        var reader = new MultipartReader(boundary, stream);

        var parts = new List<(string name, string filename, byte[] content)>();

        while (true)
        {
            var section = await reader.ReadNextSectionAsync(ct).ConfigureAwait(false);
            if (section is null)
            {
                break;
            }

            var disposition = section.GetContentDispositionHeader();
            var name = disposition?.Name.Value ?? string.Empty;
            var filename = disposition?.FileName.Value ?? string.Empty;

            using var ms = new MemoryStream();
            await section.Body.CopyToAsync(ms, ct).ConfigureAwait(false);
            var partContent = ms.ToArray();

            parts.Add((name, filename, partContent));
        }

        parts.Sort(static (a, b) => string.CompareOrdinal(a.name, b.name));

        using var combined = new MemoryStream();
        foreach (var (name, filename, content) in parts)
        {
            var prefix = Encoding.UTF8.GetBytes($"{name}|{filename}|");
            var hashInput = new byte[prefix.Length + content.Length];
            prefix.CopyTo(hashInput, 0);
            content.CopyTo(hashInput, prefix.Length);
            var partHash = SHA256.HashData(hashInput);
            combined.Write(partHash);
        }

        return combined.ToArray();
    }

    [SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase",
        Justification = "Header names in fingerprints are normalized to lowercase per HTTP/2 convention.")]
    private static string BuildHeaderSection(
        IEnumerable<string> includeHeaders,
        IEnumerable<KeyValuePair<string, StringValues>> requestHeaders)
    {
        var headerMap = new Dictionary<string, StringValues>(StringComparer.OrdinalIgnoreCase);
        foreach (var kvp in requestHeaders)
        {
            headerMap[kvp.Key] = kvp.Value;
        }

        var sorted = new SortedList<string, string>(StringComparer.Ordinal);
        foreach (var headerName in includeHeaders)
        {
            var lower = headerName.ToLowerInvariant();
            if (!sorted.ContainsKey(lower))
            {
                var values = headerMap.TryGetValue(headerName, out var sv) ? sv : StringValues.Empty;
                sorted[lower] = string.Join(",", values.ToArray());
            }
        }

        var sb = new StringBuilder();
        foreach (var (name, value) in sorted)
        {
            sb.Append(name);
            sb.Append('|');
            sb.Append(value);
            sb.Append('\n');
        }

        return sb.ToString();
    }

    private static RequestFingerprint ComputeFullHash(
        string method,
        string path,
        string scope,
        string contentType,
        string headerSection,
        byte[] canonicalBody)
    {
        var prefix = $"{method}\n{path}\n{scope}\n{contentType}\n{headerSection}\n";
        var prefixBytes = Encoding.UTF8.GetBytes(prefix);

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        sha.AppendData(prefixBytes);
        sha.AppendData(canonicalBody);
        var hash = sha.GetCurrentHash();
        return new RequestFingerprint(hash);
    }

    private static string? ParseMediaType(string? contentType)
    {
        if (contentType is null)
        {
            return null;
        }

        var idx = contentType.IndexOf(';', StringComparison.Ordinal);
        return idx >= 0
            ? contentType[..idx].Trim()
            : contentType.Trim();
    }

    private static string? ParseBoundary(string? contentType)
    {
        if (contentType is null)
        {
            return null;
        }

        foreach (var part in contentType.Split(';', StringSplitOptions.None))
        {
            var trimmed = part.Trim();
            if (trimmed.StartsWith("boundary=", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed["boundary=".Length..].Trim('"');
            }
        }

        return null;
    }
}
