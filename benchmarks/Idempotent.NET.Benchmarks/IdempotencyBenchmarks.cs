using BenchmarkDotNet.Attributes;
using Idempotent;
using Idempotent.Stores.Memory;

namespace Idempotent.Benchmarks;

[ShortRunJob]
[MemoryDiagnoser]
public class StorageKeyBenchmarks
{
    private IdempotencyKey _key;

    [GlobalSetup]
    public void Setup()
    {
        _key = new IdempotencyKey(
            "a1b2c3d4-e5f6-7890-abcd-ef1234567890",
            "user-42",
            "POST",
            "/api/v1/orders");
    }

    [Benchmark]
    public string ComputeStorageKey() => _key.ComputeStorageKey();
}

[ShortRunJob]
[MemoryDiagnoser]
public class MemoryStoreBenchmarks
{
    private MemoryIdempotencyStore _store = null!;
    private IdempotencyKey _freshKey;
    private IdempotencyKey _completedKey;
    private IdempotencyKey _inFlightKey;
    private RequestFingerprint _fp;
    private CompletedResponse _response = null!;
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

    [GlobalSetup]
    public async Task Setup()
    {
        _store = new MemoryIdempotencyStore(TimeProvider.System);
        _fp = new RequestFingerprint(System.Security.Cryptography.SHA256.HashData("benchmark-body"u8.ToArray()));
        _response = new CompletedResponse
        {
            StatusCode = 200,
            Headers = new Dictionary<string, string[]>
            {
                ["Content-Type"] = ["application/json"],
            },
            Body = """{"id":"00000000-0000-0000-0000-000000000001"}"""u8.ToArray(),
            ContentType = "application/json",
        };

        _freshKey = new IdempotencyKey(Guid.NewGuid().ToString(), "user-1", "POST", "/api/orders");
        _completedKey = new IdempotencyKey(Guid.NewGuid().ToString(), "user-1", "POST", "/api/orders");
        _inFlightKey = new IdempotencyKey(Guid.NewGuid().ToString(), "user-1", "POST", "/api/orders");

        await _store.TryClaimAsync(_completedKey, _fp, Lease, default);
        await _store.CompleteAsync(_completedKey, _response, Ttl, default);

        await _store.TryClaimAsync(_inFlightKey, _fp, Lease, default);
    }

    [GlobalCleanup]
    public void Cleanup() => _store.Dispose();

    [Benchmark]
    public async Task<ClaimResult> TryClaim_NewKey()
    {
        var key = new IdempotencyKey(Guid.NewGuid().ToString(), "user-1", "POST", "/api/orders");
        return await _store.TryClaimAsync(key, _fp, Lease, default).ConfigureAwait(false);
    }

    [Benchmark]
    public async Task<ClaimResult> TryClaim_AlreadyCompleted() =>
        await _store.TryClaimAsync(_completedKey, _fp, Lease, default).ConfigureAwait(false);

    [Benchmark]
    public async Task<ClaimResult> TryClaim_AlreadyInFlight() =>
        await _store.TryClaimAsync(_inFlightKey, _fp, Lease, default).ConfigureAwait(false);

    [Benchmark]
    public async Task<IdempotencyEntry?> GetAsync_Completed() =>
        await _store.GetAsync(_completedKey, default).ConfigureAwait(false);

    [Benchmark]
    public async Task<IdempotencyEntry?> GetAsync_Missing() =>
        await _store.GetAsync(_freshKey, default).ConfigureAwait(false);
}
