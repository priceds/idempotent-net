using Microsoft.Extensions.Hosting;

namespace Idempotent.Stores.Memory;

/// <summary>
/// A background service that periodically removes expired entries from the
/// <see cref="MemoryIdempotencyStore"/>.
/// </summary>
internal sealed class MemoryStorePurger : BackgroundService
{
    private readonly MemoryIdempotencyStore _store;
    private readonly TimeSpan _interval;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="MemoryStorePurger"/>.
    /// </summary>
    public MemoryStorePurger(
        MemoryIdempotencyStore store,
        MemoryStoreOptions options,
        TimeProvider timeProvider)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _interval = options?.PurgeInterval ?? TimeSpan.FromSeconds(60);
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(_interval, _timeProvider, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            _store.PurgeExpired();
        }
    }
}
