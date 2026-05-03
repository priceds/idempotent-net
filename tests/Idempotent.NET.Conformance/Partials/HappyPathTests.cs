using Idempotent;
using Idempotent.Conformance.Helpers;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace Idempotent.Conformance;

public abstract partial class StoreConformanceTests<TStore>
{
    [Fact]
    public async Task T01_NewKey_ExecutesHandler_AndCachesResponse()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var response = MakeResponse(200, "created");

        try
        {
            // Act
            var claimResult = await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, response, TestData.DefaultTtl, CancellationToken.None);
            var entry = await store.GetAsync(key, CancellationToken.None);

            // Assert
            claimResult.Outcome.ShouldBe(ClaimOutcome.Claimed);
            entry.ShouldNotBeNull();
            entry!.State.ShouldBe(IdempotencyState.CompletedSuccess);
            entry.Response!.Body.ShouldBe(response.Body);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T02_NewKey_With201AndLocationHeader_ReplayPreservesLocation()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var response = TestData.CreatedResponse("/orders/99");

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, response, TestData.DefaultTtl, CancellationToken.None);
            var entry = await store.GetAsync(key, CancellationToken.None);

            // Assert
            entry!.Response!.Headers.ContainsKey("Location").ShouldBeTrue();
            entry.Response.Headers["Location"].ShouldContain("/orders/99");
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T03_MultipleDistinctKeys_AllExecute_NoInterference()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var keys = new[] { MakeKey("k1", "u1"), MakeKey("k2", "u2"), MakeKey("k3", "u3") };
        var fingerprint = MakeFingerprint();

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
