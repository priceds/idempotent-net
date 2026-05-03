namespace Idempotent.Stores.Redis;

/// <summary>
/// Configuration options for <see cref="RedisIdempotencyStore"/>.
/// </summary>
public sealed class RedisStoreOptions
{
    /// <summary>
    /// Gets or sets the prefix applied to every Redis key stored by this store.
    /// Defaults to <c>"idem:"</c>.
    /// </summary>
    public string KeyPrefix { get; set; } = "idem:";

    /// <summary>
    /// Gets or sets the Redis connection string used when creating a managed
    /// <see cref="StackExchange.Redis.IConnectionMultiplexer"/> via
    /// <see cref="RedisStoreServiceCollectionExtensions.AddRedisIdempotencyStore"/>.
    /// Defaults to <c>"localhost:6379"</c>.
    /// </summary>
    public string ConnectionString { get; set; } = "localhost:6379";
}
