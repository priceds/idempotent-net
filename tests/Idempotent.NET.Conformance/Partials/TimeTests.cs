using Idempotent;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace Idempotent.Conformance;

public abstract partial class StoreConformanceTests<TStore>
{
    [Fact]
    public async Task T32_EntryPastTtl_TreatedAsNew()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var shortTtl = TimeSpan.FromSeconds(30);

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, MakeResponse(), shortTtl, CancellationToken.None);

            // Advance time past the TTL
            timeProvider.Advance(TimeSpan.FromSeconds(60));

            var result = await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);

            // Assert — expired entry treated as new; fresh claim should succeed
            result.Outcome.ShouldBe(ClaimOutcome.Claimed);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T33_LeaseExpiredButTtlNot_ReclaimAllowed()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var shortLease = TimeSpan.FromSeconds(10);
        var longTtl = TimeSpan.FromHours(24);

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, shortLease, CancellationToken.None);

            // Advance time past the lease but not the TTL
            timeProvider.Advance(TimeSpan.FromSeconds(20));

            var reclaimResult = await store.TryClaimAsync(key, fingerprint, shortLease, CancellationToken.None);

            // Assert — lease expired allows reclaim
            reclaimResult.Outcome.ShouldBe(ClaimOutcome.Claimed);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T34_WatchdogRenewsLease_LongRunningHandlerSucceeds()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var initialLease = TimeSpan.FromSeconds(10);
        var renewal = TimeSpan.FromSeconds(10);

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, initialLease, CancellationToken.None);
            var entryBeforeRenewal = await store.GetAsync(key, CancellationToken.None);
            var originalExpiry = entryBeforeRenewal!.LeaseExpiresAt;

            await store.RenewLeaseAsync(key, renewal, CancellationToken.None);

            var entryAfterRenewal = await store.GetAsync(key, CancellationToken.None);

            // Assert — lease expiry is extended after renewal
            entryAfterRenewal!.LeaseExpiresAt.ShouldBeGreaterThan(originalExpiry);
        }
        finally
        {
            DisposeStore(store);
        }
    }
}
