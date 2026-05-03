using Microsoft.Extensions.DependencyInjection;

namespace Idempotent;

/// <summary>
/// Extension methods for registering Idempotent.NET services with the DI container.
/// </summary>
public static class IdempotencyServiceCollectionExtensions
{
    /// <summary>
    /// Registers all core idempotency services.
    /// You must also register an <see cref="IIdempotencyStore"/> implementation
    /// (e.g. by calling <c>.AddMemoryIdempotencyStore()</c> on the returned builder).
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="configure">Optional action to configure <see cref="IdempotencyOptions"/>.</param>
    /// <returns>An <see cref="IIdempotencyBuilder"/> for further configuration.</returns>
    public static IIdempotencyBuilder AddIdempotency(
        this IServiceCollection services,
        Action<IdempotencyOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<IdempotencyOptions>();
        if (configure != null)
        {
            services.Configure(configure);
        }

        // Register TimeProvider if not already registered
        if (!services.Any(d => d.ServiceType == typeof(TimeProvider)))
        {
            services.AddSingleton(TimeProvider.System);
        }

        return new IdempotencyBuilder(services);
    }
}

internal sealed class IdempotencyBuilder : IIdempotencyBuilder
{
    public IdempotencyBuilder(IServiceCollection services) => Services = services;
    public IServiceCollection Services { get; }
}
