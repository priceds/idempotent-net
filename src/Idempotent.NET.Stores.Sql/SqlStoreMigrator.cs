using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Idempotent.Stores.Sql;

/// <summary>
/// Hosted service that ensures the idempotency table exists in the database when
/// the application starts.  Only runs when <see cref="SqlStoreOptions.AutoMigrate"/> is
/// <see langword="true"/>.
/// </summary>
public sealed partial class SqlStoreMigrator : IHostedService
{
    private readonly SqlIdempotencyStore _store;
    private readonly SqlStoreOptions _options;
    private readonly ILogger<SqlStoreMigrator> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="SqlStoreMigrator"/>.
    /// </summary>
    /// <param name="store">The SQL idempotency store.</param>
    /// <param name="options">Store configuration.</param>
    /// <param name="logger">Logger instance.</param>
    public SqlStoreMigrator(
        SqlIdempotencyStore store,
        SqlStoreOptions options,
        ILogger<SqlStoreMigrator> logger)
    {
        _store = store;
        _options = options;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_options.AutoMigrate)
        {
            Log.MigrationSkipped(_logger);
            return;
        }

        await _store.EnsureMigratedAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static partial class Log
    {
        [LoggerMessage(1010, LogLevel.Debug, "SQL store migration skipped — AutoMigrate is false")]
        internal static partial void MigrationSkipped(ILogger logger);
    }
}
