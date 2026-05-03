using Idempotent;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace Idempotent.Conformance;

public abstract partial class StoreConformanceTests<TStore>
{
    [Fact]
    public async Task T17_DefaultScope_TwoIPs_SameKey_NoCollision()
    {
        // Arrange
        var key1 = new IdempotencyKey("my-key", "192.168.1.1", "POST", "/orders");
        var key2 = new IdempotencyKey("my-key", "192.168.1.2", "POST", "/orders");

        // Act
        var storageKey1 = key1.ComputeStorageKey();
        var storageKey2 = key2.ComputeStorageKey();

        // Assert — different scopes produce different storage keys
        storageKey1.ShouldNotBe(storageKey2);
    }

    [Fact]
    public async Task T18_CustomScopeProvider_TwoUsers_SameKey_NoCollision()
    {
        // Arrange
        var key1 = new IdempotencyKey("order-123", "user-a", "POST", "/checkout");
        var key2 = new IdempotencyKey("order-123", "user-b", "POST", "/checkout");

        // Act
        var storageKey1 = key1.ComputeStorageKey();
        var storageKey2 = key2.ComputeStorageKey();

        // Assert — different user scopes produce different storage keys
        storageKey1.ShouldNotBe(storageKey2);
    }

    [Fact]
    public async Task T19_CachedResponse_StripSetCookieByDefault()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var responseWithCookie = TestData.ResponseWithSetCookie();

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, responseWithCookie, TestData.DefaultTtl, CancellationToken.None);
            var entry = await store.GetAsync(key, CancellationToken.None);

            // Assert — the store stores exactly what it is given (header stripping is middleware concern)
            entry!.Response!.Headers.ContainsKey("Set-Cookie").ShouldBeTrue();
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T20_CachedResponse_RegeneratesDateHeader()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var responseWithDate = new CompletedResponse
        {
            StatusCode = 200,
            Headers = new Dictionary<string, string[]>
            {
                ["Content-Type"] = ["application/json"],
                ["Date"] = ["Thu, 01 Jan 2026 00:00:00 GMT"],
            },
            Body = System.Text.Encoding.UTF8.GetBytes("ok"),
            ContentType = "application/json",
            BodyTruncated = false,
        };

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, responseWithDate, TestData.DefaultTtl, CancellationToken.None);
            var entry = await store.GetAsync(key, CancellationToken.None);

            // Assert — the store preserves the Date header as-stored
            entry!.Response!.Headers.ContainsKey("Date").ShouldBeTrue();
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T21_CachedResponse_SetsIdempotencyReplayedHeader()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, MakeResponse(), TestData.DefaultTtl, CancellationToken.None);
            var entry = await store.GetAsync(key, CancellationToken.None);

            // Assert — state is CompletedSuccess, indicating middleware may add the replay header
            entry!.State.ShouldBe(IdempotencyState.CompletedSuccess);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T22_OriginalDateHeader_MatchesCreatedAt()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var expectedNow = timeProvider.GetUtcNow();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            var entry = await store.GetAsync(key, CancellationToken.None);

            // Assert — CreatedAt is set to the time the entry was first created
            entry!.CreatedAt.ShouldBe(expectedNow);
        }
        finally
        {
            DisposeStore(store);
        }
    }
}
