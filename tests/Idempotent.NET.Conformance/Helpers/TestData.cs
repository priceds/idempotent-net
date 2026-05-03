using System.Security.Cryptography;
using System.Text;
using Idempotent;

namespace Idempotent.Conformance.Helpers;

/// <summary>
/// Factory methods that produce common test fixtures used across the conformance suite.
/// </summary>
internal static class TestData
{
    /// <summary>Default lease duration used in tests.</summary>
    public static readonly TimeSpan DefaultLease = TimeSpan.FromSeconds(30);

    /// <summary>Default TTL used in tests.</summary>
    public static readonly TimeSpan DefaultTtl = TimeSpan.FromHours(24);

    /// <summary>Creates a key with an incrementing numeric suffix for distinctness.</summary>
    public static IdempotencyKey UniqueKey(int index, string method = "POST", string path = "/orders")
        => new($"key-{index}", $"user-{index}", method, path);

    /// <summary>Creates a fingerprint from arbitrary bytes.</summary>
    public static RequestFingerprint FingerprintFromBytes(byte[] content)
    {
        var hash = SHA256.HashData(content);
        return new RequestFingerprint(hash);
    }

    /// <summary>Creates a fingerprint from a string.</summary>
    public static RequestFingerprint FingerprintFromString(string content)
        => FingerprintFromBytes(Encoding.UTF8.GetBytes(content));

    /// <summary>Creates a simple completed response.</summary>
    public static CompletedResponse SimpleResponse(int statusCode = 200, string body = "ok")
    {
        return new CompletedResponse
        {
            StatusCode = statusCode,
            Headers = new Dictionary<string, string[]>
            {
                ["Content-Type"] = ["application/json"],
            },
            Body = Encoding.UTF8.GetBytes(body),
            ContentType = "application/json",
            BodyTruncated = false,
        };
    }

    /// <summary>Creates a 201 Created response with a Location header.</summary>
    public static CompletedResponse CreatedResponse(string location = "/orders/42")
    {
        return new CompletedResponse
        {
            StatusCode = 201,
            Headers = new Dictionary<string, string[]>
            {
                ["Content-Type"] = ["application/json"],
                ["Location"] = [location],
            },
            Body = Encoding.UTF8.GetBytes(@"{""id"":42}"),
            ContentType = "application/json",
            BodyTruncated = false,
        };
    }

    /// <summary>Creates a response with a Set-Cookie header included.</summary>
    public static CompletedResponse ResponseWithSetCookie(string cookieValue = "session=abc; Path=/; HttpOnly")
    {
        return new CompletedResponse
        {
            StatusCode = 200,
            Headers = new Dictionary<string, string[]>
            {
                ["Content-Type"] = ["application/json"],
                ["Set-Cookie"] = [cookieValue],
            },
            Body = Encoding.UTF8.GetBytes(@"{""ok"":true}"),
            ContentType = "application/json",
            BodyTruncated = false,
        };
    }

    /// <summary>Creates a response with a truncated body flag set.</summary>
    public static CompletedResponse TruncatedResponse()
    {
        return new CompletedResponse
        {
            StatusCode = 200,
            Headers = new Dictionary<string, string[]>
            {
                ["Content-Type"] = ["application/octet-stream"],
            },
            Body = Array.Empty<byte>(),
            ContentType = "application/octet-stream",
            BodyTruncated = true,
        };
    }
}
