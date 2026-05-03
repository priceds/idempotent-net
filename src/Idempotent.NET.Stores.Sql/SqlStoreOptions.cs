namespace Idempotent.Stores.Sql;

/// <summary>
/// Configuration options for <see cref="SqlIdempotencyStore"/>.
/// </summary>
public sealed class SqlStoreOptions
{
    /// <summary>
    /// Gets or sets which SQL provider to use. Defaults to <see cref="SqlProvider.PostgreSql"/>.
    /// </summary>
    public SqlProvider Provider { get; set; } = SqlProvider.PostgreSql;

    /// <summary>
    /// Gets or sets the ADO.NET connection string for the target database.
    /// </summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the name of the table that stores idempotency keys.
    /// Defaults to <c>"idempotency_keys"</c>.
    /// </summary>
    public string TableName { get; set; } = "idempotency_keys";

    /// <summary>
    /// Gets or sets how often the background cleanup service runs. Defaults to 5 minutes.
    /// </summary>
    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets or sets how many expired rows the cleanup service removes per pass.
    /// Defaults to 10,000.
    /// </summary>
    public int CleanupBatchSize { get; set; } = 10_000;

    /// <summary>
    /// Gets or sets a value indicating whether the store should automatically create the
    /// required table on startup when it does not already exist.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool AutoMigrate { get; set; } = true;
}
