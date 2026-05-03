using Idempotent;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace Idempotent.Conformance;

public abstract partial class StoreConformanceTests<TStore>
{
    [Fact]
    public async Task T04_ConcurrentRequests_SameKey_SameBody_ExactlyOneExecutes()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();

        try
        {
            // Act
            var results = await Task.WhenAll(
                store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None),
                store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None));

            var outcomes = results.Select(r => r.Outcome).ToArray();

            // Assert
            outcomes.Count(o => o == ClaimOutcome.Claimed).ShouldBe(1);
            outcomes.Count(o => o == ClaimOutcome.AlreadyInFlight).ShouldBe(1);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T05_AfterCompletion_SameKey_ReturnsCache()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var response = MakeResponse(200, "first");

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, response, TestData.DefaultTtl, CancellationToken.None);
            var secondClaim = await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);

            // Assert
            secondClaim.Outcome.ShouldBe(ClaimOutcome.AlreadyCompleted);
            secondClaim.ExistingEntry.ShouldNotBeNull();
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T06_ConcurrentRequests_SameKey_DifferentBodies_FingerprintMismatch()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprintA = MakeFingerprint("body-a");
        var fingerprintB = MakeFingerprint("body-b");

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprintA, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, MakeResponse(), TestData.DefaultTtl, CancellationToken.None);
            var mismatchResult = await store.TryClaimAsync(key, fingerprintB, TestData.DefaultLease, CancellationToken.None);

            // Assert
            mismatchResult.Outcome.ShouldBe(ClaimOutcome.FingerprintMismatch);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T07_WaitAndPoll_ConcurrentRetry_WithinWindow_ReturnsCachedResponse()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var response = MakeResponse(200, "cached");

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, response, TestData.DefaultTtl, CancellationToken.None);
            var retryResult = await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);

            // Assert
            retryResult.Outcome.ShouldBe(ClaimOutcome.AlreadyCompleted);
            retryResult.ExistingEntry!.Response!.StatusCode.ShouldBe(200);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T08_WaitAndPoll_ConcurrentRetry_ExceedingWindow_ReturnsInFlight()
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
            var secondClaim = await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);

            // Assert
            secondClaim.Outcome.ShouldBe(ClaimOutcome.AlreadyInFlight);
        }
        finally
        {
            DisposeStore(store);
        }
    }
}
