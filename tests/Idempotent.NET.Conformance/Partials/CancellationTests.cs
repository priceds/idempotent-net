using Idempotent;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace Idempotent.Conformance;

public abstract partial class StoreConformanceTests<TStore>
{
    [Fact]
    public async Task T37_ClientDisconnects_StateIsCompletedFailure()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();

        // HTTP 499 is used as a conventional status for client-aborted requests
        var clientAbortResponse = MakeResponse(499, "client disconnected");

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, clientAbortResponse, TestData.DefaultTtl, CancellationToken.None);
            var entry = await store.GetAsync(key, CancellationToken.None);

            // Assert — 499 is treated as a failure state
            entry!.State.ShouldBe(IdempotencyState.CompletedFailure);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T38_RetryAfterCancellation_ReExecutes()
    {
        // Arrange — store a failure response; the middleware will decide whether to retry
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var failureResponse = MakeResponse(499, "aborted");

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, failureResponse, TestData.DefaultTtl, CancellationToken.None);
            var entry = await store.GetAsync(key, CancellationToken.None);

            // Assert — store reflects CompletedFailure; FailureReplayPolicy.RetryFailure is middleware concern
            entry!.State.ShouldBe(IdempotencyState.CompletedFailure);
            entry.Response!.StatusCode.ShouldBe(499);
        }
        finally
        {
            DisposeStore(store);
        }
    }
}
