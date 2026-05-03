using Idempotent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Idempotent.Stores.Memory;

/// <summary>
/// Extension methods for registering the in-memory idempotency store with the
/// <see cref="IServiceCollection"/>.
/// </summary>
public static class MemoryStoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="MemoryIdempotencyStore"/> as the <see cref="IIdempotencyStore"/>
    /// singleton and starts the background purger.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="configure">Optional action to configure <see cref="MemoryStoreOptions"/>.</param>
    /// <returns>The same <paramref name="services"/> for chaining.</returns>
    public static IServiceCollection AddMemoryIdempotencyStore(
        this IServiceCollection services,
        Action<MemoryStoreOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new MemoryStoreOptions();
        configure?.Invoke(options);

        services.TryAddSingleton(options);
        services.TryAddSingleton<MemoryIdempotencyStore>();
        services.TryAddSingleton<IIdempotencyStore>(sp =>
            sp.GetRequiredService<MemoryIdempotencyStore>());
        services.AddSingleton<IHostedService>(sp =>
            new MemoryStorePurger(
                sp.GetRequiredService<MemoryIdempotencyStore>(),
                sp.GetRequiredService<MemoryStoreOptions>(),
                sp.GetRequiredService<TimeProvider>()));

        return services;
    }

    /// <summary>
    /// Registers <see cref="MemoryIdempotencyStore"/> as the <see cref="IIdempotencyStore"/>
    /// singleton and starts the background purger. Fluent builder overload.
    /// </summary>
    /// <param name="builder">The idempotency builder.</param>
    /// <param name="configure">Optional action to configure <see cref="MemoryStoreOptions"/>.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static IIdempotencyBuilder AddMemoryStore(
        this IIdempotencyBuilder builder,
        Action<MemoryStoreOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddMemoryIdempotencyStore(configure);
        return builder;
    }
}
