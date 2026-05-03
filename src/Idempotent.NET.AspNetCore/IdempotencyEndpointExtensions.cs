using Idempotent.Internal;
using Microsoft.AspNetCore.Builder;

namespace Idempotent;

/// <summary>Extension methods for marking minimal API endpoints as requiring idempotency.</summary>
public static class IdempotencyEndpointExtensions
{
    /// <summary>
    /// Marks a minimal API endpoint (or any <see cref="IEndpointConventionBuilder"/>) as
    /// requiring idempotency enforcement.
    /// </summary>
    public static TBuilder RequireIdempotency<TBuilder>(
        this TBuilder builder,
        Action<IdempotencyEndpointOptionsBuilder>? configure = null)
        where TBuilder : IEndpointConventionBuilder
    {
        var opts = new IdempotencyEndpointOptionsBuilder();
        configure?.Invoke(opts);
        builder.WithMetadata(new IdempotencyEndpointMetadata(opts.Build()));
        return builder;
    }
}
