using Idempotent;
using Microsoft.Extensions.DependencyInjection;

namespace Idempotent.Mediator;

/// <summary>
/// Extension methods for registering <see cref="IdempotentBehavior{TRequest,TResponse}"/>
/// with the DI container.
/// </summary>
public static class MediatorIdempotencyServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IdempotentBehavior{TRequest,TResponse}"/> as an open-generic
    /// transient service so that any mediator pipeline (MediatR, martinothamar's Mediator)
    /// can resolve it.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Optional action to configure <see cref="IdempotencyOptions"/>.</param>
    /// <returns>The same <paramref name="services"/> for chaining.</returns>
    public static IServiceCollection AddIdempotentBehavior(
        this IServiceCollection services,
        Action<IdempotencyOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (!services.Any(d => d.ServiceType == typeof(IIdempotencyStore)))
        {
            services.AddOptions<IdempotencyOptions>();
            if (configure is not null)
            {
                services.Configure(configure);
            }
        }
        else if (configure is not null)
        {
            services.Configure(configure);
        }

        services.AddTransient(typeof(IdempotentBehavior<,>));

        return services;
    }
}
