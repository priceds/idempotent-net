using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Idempotent;

namespace Idempotent.Stores.Redis.Internal;

/// <summary>
/// Handles JSON serialization of <see cref="IdempotencyEntry"/> values for Redis storage.
/// All tick-based timestamps are stored as strings to avoid Lua cjson floating-point
/// precision loss when large Int64 values are round-tripped through cjson.encode/decode.
/// </summary>
internal static class RedisEntrySerializer
{
    // DTO mirrors the JSON stored in Redis.
    // Tick fields are stored as strings so that Lua's cjson module does not corrupt them
    // by converting them to IEEE-754 doubles (which cannot represent 64-bit tick values
    // exactly at the magnitudes used by DateTimeOffset.UtcTicks).
    internal sealed record EntryDto(
        int State,
        string FingerprintHex,
        string CreatedAtTicks,
        string? CompletedAtTicks,
        string LeaseExpiresAtTicks,
        string ExpiresAtTicks,
        int? ResponseStatusCode,
        string? ResponseHeadersJson,
        string? ResponseBodyBase64,
        string? ResponseContentType,
        bool ResponseBodyTruncated);

    internal static string Serialize(IdempotencyEntry entry)
    {
        string? headersJson = null;
        if (entry.Response?.Headers is { Count: > 0 } headers)
        {
            headersJson = JsonSerializer.Serialize(
                headers as Dictionary<string, string[]>
                    ?? headers.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToArray()),
                RedisJsonContext.Default.DictionaryStringStringArray);
        }

        string? bodyBase64 = null;
        if (entry.Response?.Body is { Length: > 0 } body)
        {
            bodyBase64 = Convert.ToBase64String(body);
        }

        var dto = new EntryDto(
            State: (int)entry.State,
            FingerprintHex: entry.Fingerprint.ToHexString(),
            CreatedAtTicks: entry.CreatedAt.UtcTicks.ToString(CultureInfo.InvariantCulture),
            CompletedAtTicks: entry.CompletedAt?.UtcTicks.ToString(CultureInfo.InvariantCulture),
            LeaseExpiresAtTicks: entry.LeaseExpiresAt.UtcTicks.ToString(CultureInfo.InvariantCulture),
            ExpiresAtTicks: entry.ExpiresAt.UtcTicks.ToString(CultureInfo.InvariantCulture),
            ResponseStatusCode: entry.Response?.StatusCode,
            ResponseHeadersJson: headersJson,
            ResponseBodyBase64: bodyBase64,
            ResponseContentType: entry.Response?.ContentType,
            ResponseBodyTruncated: entry.Response?.BodyTruncated ?? false);

        return JsonSerializer.Serialize(dto, RedisJsonContext.Default.EntryDto);
    }

    internal static IdempotencyEntry Deserialize(string json)
    {
        var dto = JsonSerializer.Deserialize(json, RedisJsonContext.Default.EntryDto)
            ?? throw new InvalidOperationException("Failed to deserialize Redis entry DTO.");

        var state = (IdempotencyState)dto.State;

        // Reconstruct the fingerprint from hex
        var fingerprintBytes = Convert.FromHexString(dto.FingerprintHex);
        var fingerprint = new RequestFingerprint(fingerprintBytes);

        CompletedResponse? response = null;
        if (dto.ResponseStatusCode.HasValue)
        {
            IReadOnlyDictionary<string, string[]> headers = new Dictionary<string, string[]>();
            if (dto.ResponseHeadersJson is not null)
            {
                headers = JsonSerializer.Deserialize(
                    dto.ResponseHeadersJson,
                    RedisJsonContext.Default.DictionaryStringStringArray)
                    ?? new Dictionary<string, string[]>();
            }

            byte[] body = Array.Empty<byte>();
            if (dto.ResponseBodyBase64 is not null)
            {
                body = Convert.FromBase64String(dto.ResponseBodyBase64);
            }

            response = new CompletedResponse
            {
                StatusCode = dto.ResponseStatusCode.Value,
                Headers = headers,
                Body = body,
                ContentType = dto.ResponseContentType,
                BodyTruncated = dto.ResponseBodyTruncated,
            };
        }

        return new IdempotencyEntry
        {
            State = state,
            Fingerprint = fingerprint,
            CreatedAt = new DateTimeOffset(
                long.Parse(dto.CreatedAtTicks, CultureInfo.InvariantCulture), TimeSpan.Zero),
            CompletedAt = dto.CompletedAtTicks is not null
                ? new DateTimeOffset(
                    long.Parse(dto.CompletedAtTicks, CultureInfo.InvariantCulture), TimeSpan.Zero)
                : null,
            LeaseExpiresAt = new DateTimeOffset(
                long.Parse(dto.LeaseExpiresAtTicks, CultureInfo.InvariantCulture), TimeSpan.Zero),
            ExpiresAt = new DateTimeOffset(
                long.Parse(dto.ExpiresAtTicks, CultureInfo.InvariantCulture), TimeSpan.Zero),
            Response = response,
        };
    }
}
