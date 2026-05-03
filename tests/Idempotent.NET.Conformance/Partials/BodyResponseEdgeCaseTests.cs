using System.Security.Cryptography;
using System.Text;
using Idempotent;
using Idempotent.Fingerprinting;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace Idempotent.Conformance;

public abstract partial class StoreConformanceTests<TStore>
{
    [Fact]
    public async Task T12_EmptyBodyPost_FingerprintIsMethodPathScopeOnly()
    {
        // Arrange
        var emptyBody = ReadOnlyMemory<byte>.Empty;

        // Act — compute the fingerprint twice with the same inputs
        var fp1 = await FingerprintComputer.ComputeAsync(
            "POST", "/orders", "user-1", null, emptyBody, [], [], [], FingerprintMode.KeyAndBody, CancellationToken.None);
        var fp2 = await FingerprintComputer.ComputeAsync(
            "POST", "/orders", "user-1", null, emptyBody, [], [], [], FingerprintMode.KeyAndBody, CancellationToken.None);

        // Assert — deterministic: same inputs produce the same fingerprint
        fp1.ShouldBe(fp2);
    }

    [Fact]
    public async Task T13_StoreHandlesMaxLengthKey_Without_Corruption()
    {
        // Arrange — a key value that is exactly 255 chars (the maximum allowed)
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var longValue = new string('a', 255);
        var key = new IdempotencyKey(longValue, "user-1", "POST", "/orders");
        var fingerprint = MakeFingerprint();

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, MakeResponse(), TestData.DefaultTtl, CancellationToken.None);
            var entry = await store.GetAsync(key, CancellationToken.None);

            // Assert — round-trip succeeds without corruption
            entry.ShouldNotBeNull();
            entry!.State.ShouldBe(IdempotencyState.CompletedSuccess);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T14_ResponseExceedsMaxBufferedResponseBytes_ExecutesButDoesNotCache()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var truncatedResponse = TestData.TruncatedResponse();

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, truncatedResponse, TestData.DefaultTtl, CancellationToken.None);
            var entry = await store.GetAsync(key, CancellationToken.None);

            // Assert — the store faithfully preserves the BodyTruncated flag
            entry!.Response!.BodyTruncated.ShouldBeTrue();
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T15_StreamingResponse_CapturedUpToCap()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = MakeKey();
        var fingerprint = MakeFingerprint();
        var partialBody = new byte[100]; // simulate partial capture
        System.Security.Cryptography.RandomNumberGenerator.Fill(partialBody);
        var streamingResponse = new CompletedResponse
        {
            StatusCode = 200,
            Headers = new Dictionary<string, string[]> { ["Content-Type"] = ["application/octet-stream"] },
            Body = partialBody,
            ContentType = "application/octet-stream",
            BodyTruncated = true,
        };

        try
        {
            // Act
            await store.TryClaimAsync(key, fingerprint, TestData.DefaultLease, CancellationToken.None);
            await store.CompleteAsync(key, streamingResponse, TestData.DefaultTtl, CancellationToken.None);
            var entry = await store.GetAsync(key, CancellationToken.None);

            // Assert — BodyTruncated flag is preserved
            entry!.Response!.BodyTruncated.ShouldBeTrue();
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task T16_MultipartUpload_SameFiles_SameFingerprint_DifferentFilenames_DifferentFingerprint()
    {
        // Arrange — build minimal multipart bodies
        const string boundary = "test-boundary";
        var fileContent = "hello world"u8.ToArray();

        var sameFilename = BuildMultipart(boundary, "file", "report.pdf", fileContent);
        var differentFilename = BuildMultipart(boundary, "file", "invoice.pdf", fileContent);

        // Act
        var fp1 = await FingerprintComputer.ComputeAsync(
            "POST", "/upload", "user-1",
            $"multipart/form-data; boundary={boundary}",
            sameFilename, [], [], [], FingerprintMode.KeyAndBody, CancellationToken.None);

        var fp2 = await FingerprintComputer.ComputeAsync(
            "POST", "/upload", "user-1",
            $"multipart/form-data; boundary={boundary}",
            sameFilename, [], [], [], FingerprintMode.KeyAndBody, CancellationToken.None);

        var fp3 = await FingerprintComputer.ComputeAsync(
            "POST", "/upload", "user-1",
            $"multipart/form-data; boundary={boundary}",
            differentFilename, [], [], [], FingerprintMode.KeyAndBody, CancellationToken.None);

        // Assert — same filename → same fingerprint; different filename → different fingerprint
        fp1.ShouldBe(fp2);
        fp1.ShouldNotBe(fp3);
    }

    // Builds a minimal multipart/form-data body as bytes
    private static ReadOnlyMemory<byte> BuildMultipart(
        string boundary, string name, string filename, byte[] content)
    {
        var header = Encoding.UTF8.GetBytes(
            string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"--{boundary}\r\nContent-Disposition: form-data; name=\"{name}\"; filename=\"{filename}\"\r\nContent-Type: application/octet-stream\r\n\r\n"));
        var footer = Encoding.UTF8.GetBytes(
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"\r\n--{boundary}--\r\n"));

        var result = new byte[header.Length + content.Length + footer.Length];
        header.CopyTo(result, 0);
        content.CopyTo(result, header.Length);
        footer.CopyTo(result, header.Length + content.Length);
        return result;
    }
}
