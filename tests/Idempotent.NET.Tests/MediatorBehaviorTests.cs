using System.Text.Json;
using Idempotent.Mediator;
using Idempotent.Stores.Memory;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace Idempotent.Tests;

public sealed class MediatorBehaviorTests
{
    [Fact]
    public async Task Handle_FirstCall_InvokesHandler_AndStoresResponse()
    {
        using var store = new MemoryIdempotencyStore(TimeProvider.System);
        var behavior = CreateBehavior(store);
        var calls = 0;

        var response = await behavior.Handle(
            new CreateOrder("order-key"),
            () =>
            {
                calls++;
                return Task.FromResult(new OrderResult(42, "created"));
            },
            CancellationToken.None);

        calls.ShouldBe(1);
        response.ShouldBe(new OrderResult(42, "created"));
    }

    [Fact]
    public async Task Handle_Replay_ReturnsStoredResponse_WithoutCallingHandler()
    {
        using var store = new MemoryIdempotencyStore(TimeProvider.System);
        var behavior = CreateBehavior(store);

        await behavior.Handle(
            new CreateOrder("order-key"),
            () => Task.FromResult(new OrderResult(42, "created")),
            CancellationToken.None);

        var replayed = await behavior.Handle(
            new CreateOrder("order-key"),
            () => throw new InvalidOperationException("Handler should not run on replay."),
            CancellationToken.None);

        replayed.ShouldBe(new OrderResult(42, "created"));
    }

    [Fact]
    public async Task Handle_FingerprintMismatch_Throws()
    {
        var store = new FingerprintMismatchStore();
        var behavior = CreateBehavior(store);

        await Should.ThrowAsync<FingerprintMismatchException>(() =>
            behavior.Handle(
                new CreateOrder("order-key"),
                () => Task.FromResult(new OrderResult(42, "created")),
                CancellationToken.None));
    }

    private static IdempotentBehavior<CreateOrder, OrderResult> CreateBehavior(IIdempotencyStore store) =>
        new(
            store,
            Options.Create(new IdempotencyOptions()),
            TimeProvider.System,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private sealed record CreateOrder(string IdempotencyKey) : IIdempotentRequest<OrderResult>;

    private sealed record OrderResult(int Id, string Status);

    private sealed class FingerprintMismatchStore : IIdempotencyStore
    {
        public Task<ClaimResult> TryClaimAsync(
            IdempotencyKey key,
            RequestFingerprint fp,
            TimeSpan lease,
            CancellationToken ct)
        {
            var existing = new IdempotencyEntry
            {
                State = IdempotencyState.CompletedSuccess,
                Fingerprint = new RequestFingerprint(new byte[32]),
                CreatedAt = DateTimeOffset.UtcNow,
                LeaseExpiresAt = DateTimeOffset.UtcNow,
                ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
            };

            return Task.FromResult(new ClaimResult(ClaimOutcome.FingerprintMismatch, existing));
        }

        public Task<IdempotencyEntry?> GetAsync(IdempotencyKey key, CancellationToken ct) =>
            Task.FromResult<IdempotencyEntry?>(null);

        public Task RenewLeaseAsync(IdempotencyKey key, TimeSpan additionalLease, CancellationToken ct) =>
            Task.CompletedTask;

        public Task CompleteAsync(IdempotencyKey key, CompletedResponse response, TimeSpan ttl, CancellationToken ct) =>
            Task.CompletedTask;

        public Task ReleaseAsync(IdempotencyKey key, CancellationToken ct) =>
            Task.CompletedTask;
    }
}
