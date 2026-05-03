using Idempotent;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace Idempotent.Conformance;

public abstract partial class StoreConformanceTests<TStore>
{
    [Fact]
    public async Task T09_HandlerThrows_ReplayFailure_SecondCallReturns500()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var response500 = MakeResponse(500, "internal error");

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, response500, TestData.DefaultTtl, CancellationToken.None);
            var replayClaim = await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);

            // Assert
            replayClaim.Outcome.ShouldBe(ClaimOutcome.AlreadyCompleted);
            replayClaim.ExistingEntry!.Response!.StatusCode.ShouldBe(500);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T10_HandlerReturns4xx_SecondCallReplays4xx()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var response400 = MakeResponse(400, "bad request");

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, response400, TestData.DefaultTtl, CancellationToken.None);
            var entry = await store.GetAsync(key, CancellationToken.None);

            // Assert
            entry!.State.ShouldBe(IdempotencyState.CompletedFailure);
            entry.Response!.StatusCode.ShouldBe(400);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T11_WorkerDiesSimulation_AfterLeaseExpiry_RetryExecutes()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var shortLease = TimeSpan.FromSeconds(30);

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, shortLease, CancellationToken.None);

            // Advance time past the lease expiry — simulates worker death
            timeProvider.Advance(TimeSpan.FromSeconds(60));

            var retryClaim = await store.TryClaimAsync(key, fingerprint, shortLease, CancellationToken.None);

            // Assert
            retryClaim.Outcome.ShouldBe(ClaimOutcome.Claimed);
        }
        finally
        {
            DisposeStore(store);
        }
    }
}
