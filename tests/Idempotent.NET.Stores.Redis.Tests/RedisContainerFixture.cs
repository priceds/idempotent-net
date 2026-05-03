using System.Diagnostics.CodeAnalysis;
using StackExchange.Redis;
using Testcontainers.Redis;
using Xunit;

namespace Idempotent.Stores.Redis.Tests;

/// <summary>
/// xUnit class fixture that starts a Redis container once for all tests in a class
/// and tears it down after. Shared state is safe because each test uses a unique key prefix.
/// </summary>
[SuppressMessage("Design", "CA1515:Consider making public types internal",
    Justification = "xUnit v3 class fixtures must be public for discovery.")]
public sealed class RedisContainerFixture : IAsyncLifetime
{
    private RedisContainer? _container;

    /// <summary>Gets the shared <see cref="IConnectionMultiplexer"/> connected to the container.</summary>
    public IConnectionMultiplexer Multiplexer { get; private set; } = null!;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        _container = new RedisBuilder()
            .WithImage("redis:7-alpine")
            .Build();
        await _container.StartAsync().ConfigureAwait(false);
        Multiplexer = await ConnectionMultiplexer
            .ConnectAsync(_container.GetConnectionString())
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Multiplexer?.Dispose();
        if (_container != null)
        {
            await _container.DisposeAsync().ConfigureAwait(false);
        }
    }
}
