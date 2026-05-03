using Idempotent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Idempotent.Stores.Sql;

/// <summary>
/// Extension methods for registering the SQL idempotency store with the DI container.
/// </summary>
public static class SqlIdempotencyServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="SqlIdempotencyStore"/> as the <see cref="IIdempotencyStore"/>
    /// and adds the migration and cleanup background services.
    /// </summary>
    /// <param name="builder">The idempotency builder.</param>
    /// <param name="configure">Action to configure <see cref="SqlStoreOptions"/>.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static IIdempotencyBuilder UseSqlStore(
        this IIdempotencyBuilder builder,
        Action<SqlStoreOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        var options = new SqlStoreOptions();
        configure(options);

        builder.Services.TryAddSingleton(options);
        builder.Services.TryAddSingleton<SqlIdempotencyStore>();

        var existing = builder.Services.FirstOrDefault(d => d.ServiceType == typeof(IIdempotencyStore));
        if (existing is not null)
        {
            builder.Services.Remove(existing);
        }

        builder.Services.AddSingleton<IIdempotencyStore>(sp =>
            sp.GetRequiredService<SqlIdempotencyStore>());

        builder.Services.AddHostedService<SqlStoreMigrator>();
        builder.Services.AddHostedService<SqlStoreCleanupService>();

        return builder;
    }
}
