using Idempotent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace Idempotent.Stores.Redis;

/// <summary>
/// Extension methods for registering the Redis idempotency store with the
/// <see cref="IServiceCollection"/>.
/// </summary>
public static class RedisStoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="RedisIdempotencyStore"/> as the <see cref="IIdempotencyStore"/>
    /// singleton. Fluent builder overload.
    /// </summary>
    /// <param name="builder">The idempotency builder.</param>
    /// <param name="connectionString">The Redis connection string.</param>
    /// <param name="keyPrefix">Optional key prefix. Defaults to <c>"idem:"</c>.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static IIdempotencyBuilder UseRedisStore(
        this IIdempotencyBuilder builder,
        string connectionString,
        string keyPrefix = "idem:")
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddRedisIdempotencyStore(connectionString, keyPrefix);
        return builder;
    }

    /// <summary>
    /// Registers <see cref="RedisIdempotencyStore"/> as the <see cref="IIdempotencyStore"/>
    /// singleton. Replaces any previously registered <see cref="IIdempotencyStore"/>.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="connectionString">The Redis connection string.</param>
    /// <param name="keyPrefix">Optional key prefix. Defaults to <c>"idem:"</c>.</param>
    /// <returns>The same <paramref name="services"/> for chaining.</returns>
    public static IServiceCollection AddRedisIdempotencyStore(
        this IServiceCollection services,
        string connectionString,
        string keyPrefix = "idem:")
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var options = new RedisStoreOptions
        {
            ConnectionString = connectionString,
            KeyPrefix = keyPrefix,
        };

        services.TryAddSingleton(options);
        services.TryAddSingleton<IConnectionMultiplexer>(
            _ => ConnectionMultiplexer.Connect(connectionString));

        // Replace any existing IIdempotencyStore registration.
        var descriptor = services
            .FirstOrDefault(d => d.ServiceType == typeof(IIdempotencyStore));
        if (descriptor != null)
        {
            services.Remove(descriptor);
        }

        services.AddSingleton<IIdempotencyStore>(sp =>
            new RedisIdempotencyStore(
                sp.GetRequiredService<IConnectionMultiplexer>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<RedisStoreOptions>()));

        return services;
    }
}
