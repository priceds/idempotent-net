using Microsoft.EntityFrameworkCore;

namespace Idempotent.Stores.EntityFrameworkCore;

/// <summary>
/// Extension methods for <see cref="ModelBuilder"/> to configure the idempotency key entity.
/// </summary>
public static class IdempotencyDbContextExtensions
{
    /// <summary>
    /// Registers <see cref="IdempotencyKeyEntity"/> in the model.
    /// Column names and the default table name (<c>"idempotency_keys"</c>) are declared via data
    /// annotations on <see cref="IdempotencyKeyEntity"/> and are respected by all EF Core providers.
    /// To rename the table, call <c>entity.ToTable("custom_name")</c> from your own
    /// <c>OnModelCreating</c> after calling this method.
    /// </summary>
    /// <param name="modelBuilder">The EF Core model builder.</param>
    /// <returns>The same <paramref name="modelBuilder"/> for chaining.</returns>
    public static ModelBuilder AddIdempotencyKeys(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<IdempotencyKeyEntity>(entity =>
        {
            entity.HasKey(e => e.StorageKey);
            entity.ToTable("idempotency_keys");
        });

        return modelBuilder;
    }
}
