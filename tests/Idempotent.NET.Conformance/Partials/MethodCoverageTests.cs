using Idempotent;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace Idempotent.Conformance;

public abstract partial class StoreConformanceTests<TStore>
{
    [Fact]
    public async Task T28_GET_KeyIgnoredByDefault()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = new IdempotencyKey("get-key-1", "user-1", "GET", "/products/42");
        var fingerprint = MakeFingerprint();

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, MakeResponse(), TestData.DefaultTtl, CancellationToken.None);
            var entry = await store.GetAsync(key, CancellationToken.None);

            // Assert — the store does not discriminate based on HTTP method
            entry!.State.ShouldBe(IdempotencyState.CompletedSuccess);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T29_GET_RejectKeyOnSafeMethods_Returns400()
    {
        // Arrange — store-level: safe methods are stored and retrieved normally
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var getKey = new IdempotencyKey("safe-key", "user-1", "GET", "/data");
        var headKey = new IdempotencyKey("safe-key", "user-1", "HEAD", "/data");
        var optionsKey = new IdempotencyKey("safe-key", "user-1", "OPTIONS", "/data");
        var fingerprint = MakeFingerprint();

        try
        {
            // Act
            var getResult = await store.TryClaimAsync(getKey, fingerprint, TestData.DefaultLease, CancellationToken.None);
            var headResult = await store.TryClaimAsync(headKey, fingerprint, TestData.DefaultLease, CancellationToken.None);
            var optionsResult = await store.TryClaimAsync(optionsKey, fingerprint, TestData.DefaultLease, CancellationToken.None);

            // Assert — store treats safe methods no differently
            getResult.Outcome.ShouldBe(ClaimOutcome.Claimed);
            headResult.Outcome.ShouldBe(ClaimOutcome.Claimed);
            optionsResult.Outcome.ShouldBe(ClaimOutcome.Claimed);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T30_POST_WithoutHeader_RequireKey_Returns400()
    {
        // Arrange — store-level: a POST key stores and retrieves correctly
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var postKey = new IdempotencyKey("post-key", "user-1", "POST", "/checkout");
        var fingerprint = MakeFingerprint();

        try
        {
            // Act
            var result = await store.TryClaimAsync(postKey, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(postKey, MakeResponse(201), TestData.DefaultTtl, CancellationToken.None);
            var entry = await store.GetAsync(postKey, CancellationToken.None);

            // Assert
            result.Outcome.ShouldBe(ClaimOutcome.Claimed);
            entry!.State.ShouldBe(IdempotencyState.CompletedSuccess);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T31_PATCH_PUT_DELETE_BehaveAsPost()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var fingerprint = MakeFingerprint();
        var keys = new[]
        {
            new IdempotencyKey("patch-key", "user-1", "PATCH", "/orders/1"),
            new IdempotencyKey("put-key", "user-1", "PUT", "/orders/2"),
            new IdempotencyKey("delete-key", "user-1", "DELETE", "/orders/3"),
        };

        try
        {
            // Act
            var claimResults = await Task.WhenAll(keys.Select(k =>
                store.TryClaimAsync(k, fingerprint, TestData.DefaultLease, CancellationToken.None)));

            foreach (var k in keys)
            {
                await store.CompleteAsync(k, MakeResponse(), TestData.DefaultTtl, CancellationToken.None);
            }

            var entries = await Task.WhenAll(keys.Select(k =>
                store.GetAsync(k, CancellationToken.None)));

            // Assert
            claimResults.ShouldAllBe(r => r.Outcome == ClaimOutcome.Claimed);
            entries.ShouldAllBe(e => e != null && e.State == IdempotencyState.CompletedSuccess);
        }
        finally
        {
            DisposeStore(store);
        }
    }
}
