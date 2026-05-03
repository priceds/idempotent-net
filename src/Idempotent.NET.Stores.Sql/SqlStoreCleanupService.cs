using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Idempotent.Stores.Sql;

/// <summary>
/// Background service that periodically deletes expired idempotency entries from the SQL table.
/// </summary>
public sealed partial class SqlStoreCleanupService : BackgroundService
{
    private readonly SqlIdempotencyStore _store;
    private readonly SqlStoreOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SqlStoreCleanupService> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="SqlStoreCleanupService"/>.
    /// </summary>
    /// <param name="store">The SQL idempotency store to clean up.</param>
    /// <param name="options">Store configuration including cleanup interval and batch size.</param>
    /// <param name="timeProvider">Time provider.</param>
    /// <param name="logger">Logger instance.</param>
    public SqlStoreCleanupService(
        SqlIdempotencyStore store,
        SqlStoreOptions options,
        TimeProvider timeProvider,
        ILogger<SqlStoreCleanupService> logger)
    {
        _store = store;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Log.CleanupStarted(_logger, _options.CleanupInterval);

        using var timer = new PeriodicTimer(_options.CleanupInterval, _timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            var nowTicks = _timeProvider.GetUtcNow().UtcTicks;
            Log.CleanupRunning(_logger);
            await _store.DeleteExpiredBatchAsync(nowTicks, stoppingToken).ConfigureAwait(false);
        }
    }

    private static partial class Log
    {
        [LoggerMessage(1020, LogLevel.Information, "SQL store cleanup service started with interval {Interval}")]
        internal static partial void CleanupStarted(ILogger logger, TimeSpan interval);

        [LoggerMessage(1021, LogLevel.Debug, "SQL store cleanup pass running")]
        internal static partial void CleanupRunning(ILogger logger);
    }
}
