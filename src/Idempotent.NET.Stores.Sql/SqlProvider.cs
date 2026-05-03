namespace Idempotent.Stores.Sql;

/// <summary>
/// Identifies which SQL database provider the <see cref="SqlIdempotencyStore"/> will connect to.
/// </summary>
public enum SqlProvider
{
    /// <summary>Microsoft SQL Server or Azure SQL.</summary>
    SqlServer,

    /// <summary>PostgreSQL (including Azure Database for PostgreSQL).</summary>
    PostgreSql,

    /// <summary>SQLite — suitable for local development and single-process deployments.</summary>
    Sqlite,
}
