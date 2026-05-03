using System.Diagnostics.CodeAnalysis;
using Idempotent.Conformance;
using Idempotent.Stores.Redis;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Idempotent.Stores.Redis.Tests;

/// <summary>
/// Runs the full <see cref="StoreConformanceTests{TStore}"/> suite against
/// <see cref="RedisIdempotencyStore"/> backed by a Testcontainers Redis instance.
/// Each test gets its own unique key prefix to ensure isolation without needing to flush Redis.
/// </summary>
[Trait("Category", "Docker")]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
    Justification = "xUnit v3 discovers and instantiates test classes via reflection.")]
[SuppressMessage("Design", "CA1515:Consider making public types internal",
    Justification = "xUnit v3 requires public test classes for discovery.")]
public sealed class RedisStoreConformanceTests
    : StoreConformanceTests<RedisIdempotencyStore>,
      IClassFixture<RedisContainerFixture>
{
    private readonly RedisContainerFixture _fixture;

    /// <summary>
    /// Initializes a new instance of <see cref="RedisStoreConformanceTests"/>.
    /// </summary>
    /// <param name="fixture">The shared Redis container fixture.</param>
    public RedisStoreConformanceTests(RedisContainerFixture fixture)
    {
        _fixture = fixture;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Each call generates a unique <see cref="RedisStoreOptions.KeyPrefix"/> via a GUID,
    /// ensuring tests are isolated even when they run against the same Redis instance.
    /// </remarks>
    protected override RedisIdempotencyStore CreateStore(FakeTimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(_fixture);
        var opts = new RedisStoreOptions
        {
            KeyPrefix = $"test:{Guid.NewGuid():N}:",
        };
        return new RedisIdempotencyStore(_fixture.Multiplexer, timeProvider, opts);
    }

    /// <inheritdoc/>
    protected override void DisposeStore(RedisIdempotencyStore store)
    {
        // No per-store cleanup needed: each store used a unique key prefix,
        // and Redis TTLs will naturally expire the keys.
    }
}
