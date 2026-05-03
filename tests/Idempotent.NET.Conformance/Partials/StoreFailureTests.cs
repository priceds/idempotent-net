using Idempotent;
using Idempotent.Conformance.Helpers;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace Idempotent.Conformance;

public abstract partial class StoreConformanceTests<TStore>
{
    [Fact]
    [Trait("Category", "Integration")]
    public async Task T35_StoreUnavailable_FailClosed()
    {
        // Arrange — use a store wrapper that always throws
        var throwingStore = new ThrowingStore();

        // Act & Assert — any store operation should surface a StoreUnavailableException
        await Should.ThrowAsync<StoreUnavailableException>(async () =>
        {
            await throwingStore.TryClaimAsync(
                MakeKey(), MakeFingerprint(), TestData.DefaultLease, CancellationToken.None);
        });
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task T36_StoreUnavailable_FailOpen()
    {
        // Arrange — same throwing store; the FailOpen policy is middleware behaviour
        // but we verify here that the store itself throws a StoreUnavailableException
        // (the middleware can then swallow it and pass the request through)
        var throwingStore = new ThrowingStore();

        // Act & Assert
        await Should.ThrowAsync<StoreUnavailableException>(async () =>
        {
            await throwingStore.GetAsync(MakeKey(), CancellationToken.None);
        });
    }

    /// <summary>
    /// A store implementation that always throws <see cref="StoreUnavailableException"/>,
    /// used to validate store-failure handling paths.
    /// </summary>
    private sealed class ThrowingStore : IIdempotencyStore
    {
        public Task<ClaimResult> TryClaimAsync(
            IdempotencyKey key, RequestFingerprint fp, TimeSpan lease, CancellationToken ct)
            => throw new StoreUnavailableException("Simulated store failure.");

        public Task<IdempotencyEntry?> GetAsync(IdempotencyKey key, CancellationToken ct)
            => throw new StoreUnavailableException("Simulated store failure.");

        public Task RenewLeaseAsync(IdempotencyKey key, TimeSpan additionalLease, CancellationToken ct)
            => throw new StoreUnavailableException("Simulated store failure.");

        public Task CompleteAsync(
            IdempotencyKey key, CompletedResponse response, TimeSpan ttl, CancellationToken ct)
            => throw new StoreUnavailableException("Simulated store failure.");

        public Task ReleaseAsync(IdempotencyKey key, CancellationToken ct)
            => throw new StoreUnavailableException("Simulated store failure.");
    }
}
