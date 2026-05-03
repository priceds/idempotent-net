using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Idempotent;
using Idempotent.Stores.Redis.Internal;
using StackExchange.Redis;

namespace Idempotent.Stores.Redis;

/// <summary>
/// An <see cref="IIdempotencyStore"/> backed by Redis via StackExchange.Redis.
/// All claim operations are performed atomically using Lua scripts to prevent race conditions
/// in distributed deployments.
/// </summary>
public sealed class RedisIdempotencyStore : IIdempotencyStore
{
    private readonly IConnectionMultiplexer _multiplexer;
    private readonly TimeProvider _timeProvider;
    private readonly RedisStoreOptions _options;

    // -----------------------------------------------------------------------
    // Lua script: atomic TryClaim
    // Checks for expired TTL (ExpiresAtTicks) and lease expiry using nowTicks.
    // Returns: "claimed" | "in_flight" | "completed:<json>" | "fingerprint_mismatch"
    // -----------------------------------------------------------------------
    private const string TryClaimScript = @"
local existing = redis.call('GET', KEYS[1])
if existing == false then
    redis.call('SET', KEYS[1], ARGV[3])
    redis.call('EXPIRE', KEYS[1], ARGV[2])
    return 'claimed'
end
local data = cjson.decode(existing)
local nowTicks = tonumber(ARGV[4])
local expiresAtTicks = tonumber(data['ExpiresAtTicks'])
if nowTicks > expiresAtTicks then
    redis.call('SET', KEYS[1], ARGV[3])
    redis.call('EXPIRE', KEYS[1], ARGV[2])
    return 'claimed'
end
local state = tonumber(data['State'])
if state == 1 then
    local leaseExpiresTicks = tonumber(data['LeaseExpiresAtTicks'])
    if nowTicks > leaseExpiresTicks then
        redis.call('SET', KEYS[1], ARGV[3])
        redis.call('EXPIRE', KEYS[1], ARGV[2])
        return 'claimed'
    end
    return 'in_flight'
end
local storedFingerprint = data['FingerprintHex']
if storedFingerprint ~= ARGV[1] then
    return 'fingerprint_mismatch'
end
return 'completed:' .. existing
";

    // -----------------------------------------------------------------------
    // Lua script: atomic CompleteAsync
    // Updates the stored entry with response data and sets the TTL.
    // Tick fields are stored as JSON strings (not numbers) to avoid cjson
    // converting large Int64 values to imprecise IEEE-754 doubles.
    // -----------------------------------------------------------------------
    private const string CompleteScript = @"
local existing = redis.call('GET', KEYS[1])
if existing == false then return false end
local data = cjson.decode(existing)
local statusCode = tonumber(ARGV[1])
if statusCode >= 200 and statusCode < 300 then
    data['State'] = 2
else
    data['State'] = 3
end
data['ResponseStatusCode'] = statusCode
data['ResponseHeadersJson'] = ARGV[2]
data['ResponseBodyBase64'] = ARGV[3]
data['ResponseContentType'] = ARGV[4]
data['ResponseBodyTruncated'] = ARGV[5] == '1'
data['CompletedAtTicks'] = ARGV[6]
data['ExpiresAtTicks'] = ARGV[7]
redis.call('SET', KEYS[1], cjson.encode(data))
redis.call('EXPIRE', KEYS[1], tonumber(ARGV[8]))
return 1
";

    // -----------------------------------------------------------------------
    // Lua script: atomic RenewLeaseAsync
    // Replaces LeaseExpiresAtTicks with the new absolute value (a string).
    // The caller has already computed the new absolute lease expiry from the
    // existing entry's LeaseExpiresAt, so no arithmetic is needed in Lua.
    // ARGV[1] = new LeaseExpiresAtTicks as a string
    // ARGV[2] = Redis TTL in seconds (integer string)
    // -----------------------------------------------------------------------
    private const string RenewLeaseScript = @"
local existing = redis.call('GET', KEYS[1])
if existing == false then return false end
local data = cjson.decode(existing)
data['LeaseExpiresAtTicks'] = ARGV[1]
redis.call('SET', KEYS[1], cjson.encode(data))
redis.call('EXPIRE', KEYS[1], tonumber(ARGV[2]))
return 1
";

    /// <summary>
    /// Initializes a new instance of <see cref="RedisIdempotencyStore"/>.
    /// </summary>
    /// <param name="multiplexer">The StackExchange.Redis connection multiplexer.</param>
    /// <param name="timeProvider">The time provider used for all timestamp operations.</param>
    /// <param name="options">Configuration options for this store instance.</param>
    public RedisIdempotencyStore(
        IConnectionMultiplexer multiplexer,
        TimeProvider timeProvider,
        RedisStoreOptions options)
    {
        _multiplexer = multiplexer ?? throw new ArgumentNullException(nameof(multiplexer));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc/>
    public async Task<ClaimResult> TryClaimAsync(
        IdempotencyKey key,
        RequestFingerprint fp,
        TimeSpan lease,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var db = GetDatabase();
        var storageKey = BuildRedisKey(key);
        var now = _timeProvider.GetUtcNow();

        // Build the in-flight entry to store if we claim successfully.
        var inFlightEntry = new IdempotencyEntry
        {
            State = IdempotencyState.InFlight,
            Fingerprint = fp,
            CreatedAt = now,
            LeaseExpiresAt = now + lease,
            ExpiresAt = DateTimeOffset.MaxValue,
        };
        var inFlightJson = RedisEntrySerializer.Serialize(inFlightEntry);

        // Use a generous Redis TTL for in-flight entries (lease + 24h buffer) so that
        // the key remains in Redis and is accessible by GetAsync etc.
        var leaseTtlSeconds = (long)Math.Ceiling(lease.TotalSeconds);
        var redisTtlSeconds = leaseTtlSeconds + (long)TimeSpan.FromHours(24).TotalSeconds;

        try
        {
            var result = await db.ScriptEvaluateAsync(
                TryClaimScript,
                keys: [(RedisKey)storageKey],
                values:
                [
                    fp.ToHexString(),                                       // ARGV[1]
                    redisTtlSeconds.ToString(CultureInfo.InvariantCulture), // ARGV[2] — Redis TTL in seconds
                    inFlightJson,                                           // ARGV[3] — serialized InFlight entry
                    now.UtcTicks.ToString(CultureInfo.InvariantCulture),    // ARGV[4] — current ticks
                ]).ConfigureAwait(false);

            var outcome = (string)result!;
            return outcome switch
            {
                "claimed" => new ClaimResult(ClaimOutcome.Claimed, null),
                "in_flight" => new ClaimResult(ClaimOutcome.AlreadyInFlight, await GetAsync(key, ct).ConfigureAwait(false)),
                "fingerprint_mismatch" => new ClaimResult(ClaimOutcome.FingerprintMismatch, await GetAsync(key, ct).ConfigureAwait(false)),
                _ when outcome.StartsWith("completed:", StringComparison.Ordinal) =>
                    ParseCompletedResult(outcome),
                _ => throw new StoreUnavailableException($"Unexpected Lua script result: {outcome}"),
            };
        }
        catch (RedisConnectionException ex)
        {
            throw new StoreUnavailableException("Redis connection failed during TryClaimAsync.", ex);
        }
        catch (RedisException ex)
        {
            throw new StoreUnavailableException("Redis error during TryClaimAsync.", ex);
        }
    }

    /// <inheritdoc/>
    public async Task<IdempotencyEntry?> GetAsync(IdempotencyKey key, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var db = GetDatabase();
        var storageKey = BuildRedisKey(key);

        try
        {
            var value = (string?)await db.StringGetAsync(storageKey).ConfigureAwait(false);
            if (value is null)
            {
                return null;
            }

            var entry = RedisEntrySerializer.Deserialize(value);

            // Check logical TTL expiry (needed when FakeTimeProvider advances time
            // without Redis actually expiring the key).
            if (entry.ExpiresAt < _timeProvider.GetUtcNow())
            {
                return null;
            }

            return entry;
        }
        catch (RedisConnectionException ex)
        {
            throw new StoreUnavailableException("Redis connection failed during GetAsync.", ex);
        }
        catch (RedisException ex)
        {
            throw new StoreUnavailableException("Redis error during GetAsync.", ex);
        }
    }

    /// <inheritdoc/>
    public async Task RenewLeaseAsync(IdempotencyKey key, TimeSpan additionalLease, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var db = GetDatabase();
        var storageKey = BuildRedisKey(key);

        try
        {
            // Fetch the existing entry to get current LeaseExpiresAt for additive renewal.
            // This is non-atomic (GET + SET) but is safe because only the owning process
            // calls RenewLeaseAsync, so no concurrent writes to this key are expected.
            var raw = (string?)await db.StringGetAsync(storageKey).ConfigureAwait(false);
            if (raw is null)
            {
                return; // Entry gone — nothing to renew
            }

            var existing = RedisEntrySerializer.Deserialize(raw);
            var newLeaseExpiresAt = existing.LeaseExpiresAt + additionalLease;
            var redisTtlSeconds = (long)Math.Ceiling((newLeaseExpiresAt - _timeProvider.GetUtcNow()).TotalSeconds)
                + (long)TimeSpan.FromHours(24).TotalSeconds;

            await db.ScriptEvaluateAsync(
                RenewLeaseScript,
                keys: [(RedisKey)storageKey],
                values:
                [
                    newLeaseExpiresAt.UtcTicks.ToString(CultureInfo.InvariantCulture), // ARGV[1] — new absolute lease expiry ticks
                    redisTtlSeconds.ToString(CultureInfo.InvariantCulture),             // ARGV[2] — Redis TTL in seconds
                ]).ConfigureAwait(false);
        }
        catch (RedisConnectionException ex)
        {
            throw new StoreUnavailableException("Redis connection failed during RenewLeaseAsync.", ex);
        }
        catch (RedisException ex)
        {
            throw new StoreUnavailableException("Redis error during RenewLeaseAsync.", ex);
        }
    }

    /// <inheritdoc/>
    public async Task CompleteAsync(
        IdempotencyKey key,
        CompletedResponse response,
        TimeSpan ttl,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(response);
        ct.ThrowIfCancellationRequested();

        var db = GetDatabase();
        var storageKey = BuildRedisKey(key);
        var now = _timeProvider.GetUtcNow();
        var expiresAt = now + ttl;
        var ttlSeconds = (long)Math.Ceiling(ttl.TotalSeconds);

        // Serialize headers and body
        string headersJson = "{}";
        if (response.Headers is { Count: > 0 } headers)
        {
            headersJson = System.Text.Json.JsonSerializer.Serialize(
                headers as Dictionary<string, string[]>
                    ?? headers.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToArray()),
                RedisJsonContext.Default.DictionaryStringStringArray);
        }

        var bodyBase64 = response.Body is { Length: > 0 }
            ? Convert.ToBase64String(response.Body)
            : string.Empty;

        try
        {
            await db.ScriptEvaluateAsync(
                CompleteScript,
                keys: [(RedisKey)storageKey],
                values:
                [
                    response.StatusCode.ToString(CultureInfo.InvariantCulture),  // ARGV[1]
                    headersJson,                                                  // ARGV[2]
                    bodyBase64,                                                   // ARGV[3]
                    response.ContentType ?? string.Empty,                        // ARGV[4]
                    response.BodyTruncated ? "1" : "0",                         // ARGV[5]
                    now.UtcTicks.ToString(CultureInfo.InvariantCulture),         // ARGV[6] — completed at ticks
                    expiresAt.UtcTicks.ToString(CultureInfo.InvariantCulture),   // ARGV[7] — expires at ticks
                    ttlSeconds.ToString(CultureInfo.InvariantCulture),           // ARGV[8] — Redis TTL in seconds
                ]).ConfigureAwait(false);
        }
        catch (RedisConnectionException ex)
        {
            throw new StoreUnavailableException("Redis connection failed during CompleteAsync.", ex);
        }
        catch (RedisException ex)
        {
            throw new StoreUnavailableException("Redis error during CompleteAsync.", ex);
        }
    }

    /// <inheritdoc/>
    public async Task ReleaseAsync(IdempotencyKey key, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var db = GetDatabase();
        var storageKey = BuildRedisKey(key);

        try
        {
            await db.KeyDeleteAsync(storageKey).ConfigureAwait(false);
        }
        catch (RedisConnectionException ex)
        {
            throw new StoreUnavailableException("Redis connection failed during ReleaseAsync.", ex);
        }
        catch (RedisException ex)
        {
            throw new StoreUnavailableException("Redis error during ReleaseAsync.", ex);
        }
    }

    // -----------------------------------------------------------------------
    // Private helpers
    // -----------------------------------------------------------------------

    private IDatabase GetDatabase() => _multiplexer.GetDatabase();

    private string BuildRedisKey(IdempotencyKey key) =>
        _options.KeyPrefix + key.ComputeStorageKey();

    [SuppressMessage("Globalization", "CA1307:Specify StringComparison for clarity",
        Justification = "Substring is used after an ordinal StartsWith check above.")]
    private static ClaimResult ParseCompletedResult(string outcome)
    {
        // outcome = "completed:<json>"
        var json = outcome["completed:".Length..];
        var entry = RedisEntrySerializer.Deserialize(json);
        return new ClaimResult(ClaimOutcome.AlreadyCompleted, entry);
    }
}
