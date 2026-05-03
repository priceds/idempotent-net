using System.Diagnostics;
using Idempotent;
using Idempotent.Telemetry;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace Idempotent.Conformance;

public abstract partial class StoreConformanceTests<TStore>
{
    [Fact]
    public async Task T39_ResponseCompression_CachedUncompressed()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var body = System.Text.Encoding.UTF8.GetBytes(@"{""result"":""ok""}");
        var response = new CompletedResponse
        {
            StatusCode = 200,
            Headers = new Dictionary<string, string[]> { ["Content-Type"] = ["application/json"] },
            Body = body,
            ContentType = "application/json",
            BodyTruncated = false,
        };

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, response, TestData.DefaultTtl, CancellationToken.None);
            var entry = await store.GetAsync(key, CancellationToken.None);

            // Assert — body round-trips without modification and is not truncated
            entry!.Response!.BodyTruncated.ShouldBeFalse();
            entry.Response.Body.ShouldBe(body);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public void T40_OpenTelemetry_SpansAnnotated()
    {
        // Arrange & Act
        var sourceName = IdempotencyActivity.SourceName;

        // Assert — the activity source is registered under the expected name
        sourceName.ShouldBe("Idempotent.NET");
        IdempotencyActivity.Source.Name.ShouldBe("Idempotent.NET");
    }
}
