using System.Text.RegularExpressions;

namespace Idempotent.Parsing;

/// <summary>
/// Parses the value of the <c>Idempotency-Key</c> HTTP header.
/// Supports both strict RFC 8941 quoted-string form and a loose unquoted form.
/// </summary>
public static partial class IdempotencyHeaderParser
{
    /// <summary>Maximum allowed length of the unquoted key value.</summary>
    public const int DefaultMaxLength = 255;

    // Valid chars in a key value: [A-Za-z0-9_-]
    [GeneratedRegex(@"^[A-Za-z0-9_\-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex ValidKeyCharactersRegex();

    /// <summary>
    /// Attempts to parse the raw header value into a validated idempotency key string.
    /// </summary>
    /// <param name="headerValue">The raw value of the Idempotency-Key header.</param>
    /// <param name="looseMode">
    /// When <see langword="true"/>, both bare tokens (e.g. <c>abc</c>) and RFC 8941
    /// quoted strings (e.g. <c>"abc"</c>) are accepted.
    /// When <see langword="false"/>, only RFC 8941 quoted strings are accepted.
    /// </param>
    /// <param name="maxLength">Maximum allowed length of the unquoted key value.</param>
    /// <param name="key">
    /// The unquoted key value when the method returns <see langword="true"/>;
    /// <see langword="null"/> otherwise.
    /// </param>
    /// <param name="error">
    /// A human-readable error description when the method returns <see langword="false"/>;
    /// <see langword="null"/> otherwise.
    /// </param>
    /// <returns>
    /// <see langword="true"/> if the header value is valid; <see langword="false"/> otherwise.
    /// </returns>
    public static bool TryParse(
        string? headerValue,
        bool looseMode,
        int maxLength,
        out string? key,
        out string? error)
    {
        key = null;
        error = null;

        if (string.IsNullOrEmpty(headerValue))
        {
            error = "Idempotency-Key header is missing or empty.";
            return false;
        }

        // Reject CRLF injection regardless of mode
        if (headerValue.Contains('\r', StringComparison.Ordinal) ||
            headerValue.Contains('\n', StringComparison.Ordinal))
        {
            error = "Idempotency-Key header contains illegal CRLF characters.";
            return false;
        }

        string candidate;

        if (headerValue.StartsWith('"') && headerValue.EndsWith('"') && headerValue.Length >= 2)
        {
            // RFC 8941 quoted string: strip surrounding quotes
            candidate = headerValue[1..^1];
        }
        else if (looseMode)
        {
            // Bare token accepted in loose mode
            candidate = headerValue;
        }
        else
        {
            error = "Idempotency-Key header must be an RFC 8941 quoted string (strict mode).";
            return false;
        }

        if (candidate.Length > maxLength)
        {
            error = $"Idempotency-Key header exceeds maximum length of {maxLength} characters.";
            return false;
        }

        if (!ValidKeyCharactersRegex().IsMatch(candidate))
        {
            error = "Idempotency-Key header contains characters outside the allowed set [A-Za-z0-9_-].";
            return false;
        }

        key = candidate;
        return true;
    }
}
