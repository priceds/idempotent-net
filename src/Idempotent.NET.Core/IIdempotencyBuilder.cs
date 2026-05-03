using Microsoft.Extensions.DependencyInjection;

namespace Idempotent;

/// <summary>
/// Fluent builder returned by <c>AddIdempotency()</c> for chaining store and middleware
/// registrations.
/// </summary>
public interface IIdempotencyBuilder
{
    /// <summary>Gets the underlying service collection.</summary>
    IServiceCollection Services { get; }
}
