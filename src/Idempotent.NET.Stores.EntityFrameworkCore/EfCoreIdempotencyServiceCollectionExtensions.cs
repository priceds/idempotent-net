using Idempotent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Idempotent.Stores.EntityFrameworkCore;

/// <summary>
/// Extension methods for registering the EF Core idempotency store with the DI container.
/// </summary>
public static class EfCoreIdempotencyServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="EfCoreIdempotencyStore{TContext}"/> as the
    /// <see cref="IIdempotencyStore"/>. The <typeparamref name="TContext"/> must already be
    /// registered in the DI container.
    /// </summary>
    /// <typeparam name="TContext">The application's <see cref="DbContext"/> type.</typeparam>
    /// <param name="builder">The idempotency builder.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static IIdempotencyBuilder UseEntityFrameworkCoreStore<TContext>(
        this IIdempotencyBuilder builder)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);

        var existing = builder.Services.FirstOrDefault(d => d.ServiceType == typeof(IIdempotencyStore));
        if (existing is not null)
        {
            builder.Services.Remove(existing);
        }

        builder.Services.AddSingleton<IIdempotencyStore>(sp =>
            new EfCoreIdempotencyStore<TContext>(
                () => sp.GetRequiredService<TContext>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<EfCoreIdempotencyStore<TContext>>>()));

        return builder;
    }
}
