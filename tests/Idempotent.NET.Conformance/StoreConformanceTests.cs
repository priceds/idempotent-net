using System.Security.Cryptography;
using System.Text;
using Idempotent;
using Microsoft.Extensions.Time.Testing;

namespace Idempotent.Conformance;

/// <summary>
/// Abstract conformance test suite for <see cref="IIdempotencyStore"/> implementations.
/// Derive from this class in a concrete test project and implement <see cref="CreateStore"/>
/// and <see cref="DisposeStore"/> to run all 60 scenarios against a specific store.
/// </summary>
/// <typeparam name="TStore">The <see cref="IIdempotencyStore"/> implementation under test.</typeparam>
public abstract partial class StoreConformanceTests<TStore> where TStore : IIdempotencyStore
{
    /// <summary>
    /// Creates a new instance of the store backed by the supplied time provider.
    /// Called once per test.
    /// </summary>
    protected abstract TStore CreateStore(FakeTimeProvider timeProvider);

    /// <summary>
    /// Disposes the store after a test completes. May be a no-op for in-memory stores.
    /// </summary>
    protected abstract void DisposeStore(TStore store);

    /// <summary>Gets a default <see cref="IdempotencyOptions"/> instance.</summary>
    protected IdempotencyOptions DefaultOptions { get; } = new();

    /// <summary>Creates a standard <see cref="IdempotencyKey"/> for use in tests.</summary>
    protected static IdempotencyKey MakeKey(
        string value = "key-1",
        string scope = "user-1",
        string method = "POST",
        string path = "/orders")
        => new(value, scope, method, path);

    /// <summary>Creates a <see cref="RequestFingerprint"/> from a string.</summary>
    protected static RequestFingerprint MakeFingerprint(string content = "body-1")
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(content));
        return new RequestFingerprint(bytes);
    }

    /// <summary>Creates a <see cref="CompletedResponse"/> with the given status and body.</summary>
    protected static CompletedResponse MakeResponse(int statusCode = 200, string body = "ok")
    {
        var headers = new Dictionary<string, string[]>
        {
            ["Content-Type"] = ["application/json"],
        };
        return new CompletedResponse
        {
            StatusCode = statusCode,
            Headers = headers,
            Body = Encoding.UTF8.GetBytes(body),
            ContentType = "application/json",
            BodyTruncated = false,
        };
    }
}
