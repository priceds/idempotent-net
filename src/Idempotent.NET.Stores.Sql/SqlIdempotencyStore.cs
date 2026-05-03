using System.Data;
using System.Data.Common;
using System.Text.Json;
using Idempotent;
using Microsoft.Extensions.Logging;

namespace Idempotent.Stores.Sql;

/// <summary>
/// An <see cref="IIdempotencyStore"/> backed by a relational database via raw ADO.NET.
/// Supports SQL Server, PostgreSQL, and SQLite.
/// </summary>
public sealed partial class SqlIdempotencyStore : IIdempotencyStore
{
    private readonly SqlStoreOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SqlIdempotencyStore> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="SqlIdempotencyStore"/>.
    /// </summary>
    /// <param name="options">Configuration options including provider and connection string.</param>
    /// <param name="timeProvider">Time provider used for all timestamp decisions.</param>
    /// <param name="logger">Logger instance.</param>
    public SqlIdempotencyStore(
        SqlStoreOptions options,
        TimeProvider timeProvider,
        ILogger<SqlIdempotencyStore> logger)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc/>
    public async Task<ClaimResult> TryClaimAsync(
        IdempotencyKey key,
        RequestFingerprint fp,
        TimeSpan lease,
        CancellationToken ct)
    {
        var storageKey = key.ComputeStorageKey();
        var now = _timeProvider.GetUtcNow();
        var leaseExpiry = now + lease;

        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync(ct).ConfigureAwait(false);
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

            var existing = await SelectForUpdateAsync(conn, tx, storageKey, ct).ConfigureAwait(false);

            if (existing is null || existing.ExpiresAtTicks < now.UtcTicks)
            {
                await UpsertInFlightAsync(conn, tx, storageKey, fp, now, leaseExpiry, ct).ConfigureAwait(false);
                await tx.CommitAsync(ct).ConfigureAwait(false);
                return new ClaimResult(ClaimOutcome.Claimed, null);
            }

            if (existing.State == (int)IdempotencyState.InFlight)
            {
                if (existing.LeaseExpiresAtTicks < now.UtcTicks)
                {
                    await UpdateInFlightAsync(conn, tx, storageKey, fp, now, leaseExpiry, ct).ConfigureAwait(false);
                    await tx.CommitAsync(ct).ConfigureAwait(false);
                    return new ClaimResult(ClaimOutcome.Claimed, null);
                }

                await tx.RollbackAsync(ct).ConfigureAwait(false);
                return new ClaimResult(ClaimOutcome.AlreadyInFlight, MapToEntry(existing));
            }

            var storedFp = new RequestFingerprint(Convert.FromHexString(existing.FingerprintHex));
            if (!storedFp.Equals(fp))
            {
                await tx.RollbackAsync(ct).ConfigureAwait(false);
                return new ClaimResult(ClaimOutcome.FingerprintMismatch, MapToEntry(existing));
            }

            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return new ClaimResult(ClaimOutcome.AlreadyCompleted, MapToEntry(existing));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.ClaimFailed(_logger, storageKey, ex);
            throw new StoreUnavailableException("SQL store TryClaimAsync failed.", ex);
        }
    }

    /// <inheritdoc/>
    public async Task<IdempotencyEntry?> GetAsync(IdempotencyKey key, CancellationToken ct)
    {
        var storageKey = key.ComputeStorageKey();
        var now = _timeProvider.GetUtcNow();

        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync(ct).ConfigureAwait(false);

            var row = await SelectRowAsync(conn, null, storageKey, ct).ConfigureAwait(false);

            if (row is null || row.ExpiresAtTicks < now.UtcTicks)
            {
                return null;
            }

            return MapToEntry(row);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.GetFailed(_logger, storageKey, ex);
            throw new StoreUnavailableException("SQL store GetAsync failed.", ex);
        }
    }

    /// <inheritdoc/>
    public async Task RenewLeaseAsync(IdempotencyKey key, TimeSpan additionalLease, CancellationToken ct)
    {
        var storageKey = key.ComputeStorageKey();
        var now = _timeProvider.GetUtcNow();

        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync(ct).ConfigureAwait(false);

            var newLeaseExpiry = now + additionalLease;
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"UPDATE {_options.TableName} SET lease_expires_at_ticks = {Param("lease")} WHERE storage_key = {Param("k")}";
            AddParam(cmd, "lease", newLeaseExpiry.UtcTicks);
            AddParam(cmd, "k", storageKey);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.RenewLeaseFailed(_logger, storageKey, ex);
            throw new StoreUnavailableException("SQL store RenewLeaseAsync failed.", ex);
        }
    }

    /// <inheritdoc/>
    public async Task CompleteAsync(
        IdempotencyKey key,
        CompletedResponse response,
        TimeSpan ttl,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(response);
        var storageKey = key.ComputeStorageKey();
        var now = _timeProvider.GetUtcNow();
        var expiresAt = now + ttl;
        var state = response.StatusCode is >= 200 and < 300
            ? (int)IdempotencyState.CompletedSuccess
            : (int)IdempotencyState.CompletedFailure;

        var headersJson = JsonSerializer.Serialize(
            response.Headers as Dictionary<string, string[]>
            ?? response.Headers.ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
            SqlHeadersJsonContext.Default.DictionaryStringStringArray);

        var bodyBase64 = Convert.ToBase64String(response.Body);

        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync(ct).ConfigureAwait(false);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                UPDATE {_options.TableName}
                SET state = {Param("state")},
                    completed_at_ticks = {Param("completed")},
                    expires_at_ticks = {Param("expires")},
                    response_status_code = {Param("status")},
                    response_headers_json = {Param("headers")},
                    response_body_base64 = {Param("body")},
                    response_content_type = {Param("ct")},
                    response_body_truncated = {Param("truncated")}
                WHERE storage_key = {Param("k")}
                """;
            AddParam(cmd, "state", state);
            AddParam(cmd, "completed", now.UtcTicks);
            AddParam(cmd, "expires", expiresAt.UtcTicks);
            AddParam(cmd, "status", response.StatusCode);
            AddParam(cmd, "headers", headersJson);
            AddParam(cmd, "body", bodyBase64);
            AddParam(cmd, "ct", (object?)response.ContentType ?? DBNull.Value);
            AddParam(cmd, "truncated", response.BodyTruncated ? 1 : 0);
            AddParam(cmd, "k", storageKey);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.CompleteFailed(_logger, storageKey, ex);
            throw new StoreUnavailableException("SQL store CompleteAsync failed.", ex);
        }
    }

    /// <inheritdoc/>
    public async Task ReleaseAsync(IdempotencyKey key, CancellationToken ct)
    {
        var storageKey = key.ComputeStorageKey();

        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync(ct).ConfigureAwait(false);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"DELETE FROM {_options.TableName} WHERE storage_key = {Param("k")}";
            AddParam(cmd, "k", storageKey);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.ReleaseFailed(_logger, storageKey, ex);
            throw new StoreUnavailableException("SQL store ReleaseAsync failed.", ex);
        }
    }

    /// <summary>
    /// Ensures the idempotency table exists, creating it if necessary.
    /// Called on startup by <see cref="SqlStoreMigrator"/>.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    public async Task EnsureMigratedAsync(CancellationToken ct)
    {
        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = BuildDdl();
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            Log.Migrated(_logger, _options.TableName);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.MigrationFailed(_logger, _options.TableName, ex);
            throw new StoreUnavailableException("SQL store migration failed.", ex);
        }
    }

    internal async Task DeleteExpiredBatchAsync(long nowTicks, CancellationToken ct)
    {
        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = BuildCleanupSql(nowTicks);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.CleanupFailed(_logger, ex);
        }
    }

    private DbConnection CreateConnection() => _options.Provider switch
    {
        SqlProvider.SqlServer => new Microsoft.Data.SqlClient.SqlConnection(_options.ConnectionString),
        SqlProvider.PostgreSql => new Npgsql.NpgsqlConnection(_options.ConnectionString),
        SqlProvider.Sqlite => new Microsoft.Data.Sqlite.SqliteConnection(_options.ConnectionString),
        _ => throw new InvalidOperationException($"Unknown SqlProvider: {_options.Provider}"),
    };

    private static string Param(string name) => $"@{name}";

    private static void AddParam(DbCommand cmd, string name, object? value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(p);
    }

    private async Task<SqlRow?> SelectForUpdateAsync(
        DbConnection conn, DbTransaction tx, string storageKey, CancellationToken ct)
    {
        var lockHint = _options.Provider switch
        {
            SqlProvider.SqlServer => $"WITH (UPDLOCK, ROWLOCK)",
            SqlProvider.PostgreSql => "FOR UPDATE",
            _ => string.Empty,
        };

        string sql;
        if (_options.Provider == SqlProvider.SqlServer)
        {
            sql = $"SELECT * FROM {_options.TableName} {lockHint} WHERE storage_key = {Param("k")}";
        }
        else if (_options.Provider == SqlProvider.PostgreSql)
        {
            sql = $"SELECT * FROM {_options.TableName} WHERE storage_key = {Param("k")} {lockHint}";
        }
        else
        {
            sql = $"SELECT * FROM {_options.TableName} WHERE storage_key = {Param("k")}";
        }

        return await SelectRowInternalAsync(conn, tx, sql, storageKey, ct).ConfigureAwait(false);
    }

    private Task<SqlRow?> SelectRowAsync(
        DbConnection conn, DbTransaction? tx, string storageKey, CancellationToken ct)
    {
        var sql = $"SELECT * FROM {_options.TableName} WHERE storage_key = {Param("k")}";
        return SelectRowInternalAsync(conn, tx, sql, storageKey, ct);
    }

    private static async Task<SqlRow?> SelectRowInternalAsync(
        DbConnection conn, DbTransaction? tx, string sql, string storageKey, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = tx;
        AddParam(cmd, "k", storageKey);

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        var ordCompleted = reader.GetOrdinal("completed_at_ticks");
        var ordStatus = reader.GetOrdinal("response_status_code");
        var ordHeaders = reader.GetOrdinal("response_headers_json");
        var ordBody = reader.GetOrdinal("response_body_base64");
        var ordCt = reader.GetOrdinal("response_content_type");

        long? completedAtTicks = await reader.IsDBNullAsync(ordCompleted, ct).ConfigureAwait(false)
            ? null : reader.GetInt64(ordCompleted);
        int? responseStatusCode = await reader.IsDBNullAsync(ordStatus, ct).ConfigureAwait(false)
            ? null : reader.GetInt32(ordStatus);
        string? responseHeadersJson = await reader.IsDBNullAsync(ordHeaders, ct).ConfigureAwait(false)
            ? null : reader.GetString(ordHeaders);
        string? responseBodyBase64 = await reader.IsDBNullAsync(ordBody, ct).ConfigureAwait(false)
            ? null : reader.GetString(ordBody);
        string? responseContentType = await reader.IsDBNullAsync(ordCt, ct).ConfigureAwait(false)
            ? null : reader.GetString(ordCt);

        return new SqlRow
        {
            State = reader.GetInt32(reader.GetOrdinal("state")),
            FingerprintHex = reader.GetString(reader.GetOrdinal("fingerprint_hex")),
            CreatedAtTicks = reader.GetInt64(reader.GetOrdinal("created_at_ticks")),
            CompletedAtTicks = completedAtTicks,
            LeaseExpiresAtTicks = reader.GetInt64(reader.GetOrdinal("lease_expires_at_ticks")),
            ExpiresAtTicks = reader.GetInt64(reader.GetOrdinal("expires_at_ticks")),
            ResponseStatusCode = responseStatusCode,
            ResponseHeadersJson = responseHeadersJson,
            ResponseBodyBase64 = responseBodyBase64,
            ResponseContentType = responseContentType,
            ResponseBodyTruncated = reader.GetInt32(reader.GetOrdinal("response_body_truncated")) != 0,
        };
    }

    private async Task UpsertInFlightAsync(
        DbConnection conn, DbTransaction tx,
        string storageKey, RequestFingerprint fp,
        DateTimeOffset now, DateTimeOffset leaseExpiry,
        CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;

        // Delete any expired row first, then insert fresh
        cmd.CommandText = $"DELETE FROM {_options.TableName} WHERE storage_key = {Param("k")}";
        AddParam(cmd, "k", storageKey);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);

        cmd.CommandText = $"""
            INSERT INTO {_options.TableName}
                (storage_key, state, fingerprint_hex, created_at_ticks, completed_at_ticks,
                 lease_expires_at_ticks, expires_at_ticks, response_status_code,
                 response_headers_json, response_body_base64, response_content_type, response_body_truncated)
            VALUES ({Param("k")}, {Param("state")}, {Param("fp")}, {Param("created")}, NULL,
                    {Param("lease")}, {Param("expires")}, NULL, NULL, NULL, NULL, 0)
            """;
        cmd.Parameters.Clear();
        AddParam(cmd, "k", storageKey);
        AddParam(cmd, "state", (int)IdempotencyState.InFlight);
        AddParam(cmd, "fp", fp.ToHexString());
        AddParam(cmd, "created", now.UtcTicks);
        AddParam(cmd, "lease", leaseExpiry.UtcTicks);
        AddParam(cmd, "expires", DateTimeOffset.MaxValue.UtcTicks);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private async Task UpdateInFlightAsync(
        DbConnection conn, DbTransaction tx,
        string storageKey, RequestFingerprint fp,
        DateTimeOffset now, DateTimeOffset leaseExpiry,
        CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"""
            UPDATE {_options.TableName}
            SET state = {Param("state")}, fingerprint_hex = {Param("fp")},
                created_at_ticks = {Param("created")}, lease_expires_at_ticks = {Param("lease")},
                expires_at_ticks = {Param("expires")}, completed_at_ticks = NULL,
                response_status_code = NULL, response_headers_json = NULL,
                response_body_base64 = NULL, response_content_type = NULL, response_body_truncated = 0
            WHERE storage_key = {Param("k")}
            """;
        AddParam(cmd, "state", (int)IdempotencyState.InFlight);
        AddParam(cmd, "fp", fp.ToHexString());
        AddParam(cmd, "created", now.UtcTicks);
        AddParam(cmd, "lease", leaseExpiry.UtcTicks);
        AddParam(cmd, "expires", DateTimeOffset.MaxValue.UtcTicks);
        AddParam(cmd, "k", storageKey);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private string BuildDdl() => _options.Provider switch
    {
        SqlProvider.PostgreSql => $"""
            CREATE TABLE IF NOT EXISTS {_options.TableName} (
                storage_key                VARCHAR(64)  NOT NULL PRIMARY KEY,
                state                      INTEGER      NOT NULL,
                fingerprint_hex            VARCHAR(64)  NOT NULL,
                created_at_ticks           BIGINT       NOT NULL,
                completed_at_ticks         BIGINT,
                lease_expires_at_ticks     BIGINT       NOT NULL,
                expires_at_ticks           BIGINT       NOT NULL,
                response_status_code       INTEGER,
                response_headers_json      TEXT,
                response_body_base64       TEXT,
                response_content_type      TEXT,
                response_body_truncated    INTEGER      NOT NULL DEFAULT 0
            )
            """,
        SqlProvider.Sqlite => $"""
            CREATE TABLE IF NOT EXISTS {_options.TableName} (
                storage_key                TEXT         NOT NULL PRIMARY KEY,
                state                      INTEGER      NOT NULL,
                fingerprint_hex            TEXT         NOT NULL,
                created_at_ticks           INTEGER      NOT NULL,
                completed_at_ticks         INTEGER,
                lease_expires_at_ticks     INTEGER      NOT NULL,
                expires_at_ticks           INTEGER      NOT NULL,
                response_status_code       INTEGER,
                response_headers_json      TEXT,
                response_body_base64       TEXT,
                response_content_type      TEXT,
                response_body_truncated    INTEGER      NOT NULL DEFAULT 0
            )
            """,
        SqlProvider.SqlServer => $"""
            IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = '{_options.TableName}' AND type = 'U')
            CREATE TABLE {_options.TableName} (
                storage_key                NVARCHAR(64)  NOT NULL PRIMARY KEY,
                state                      INT           NOT NULL,
                fingerprint_hex            NVARCHAR(64)  NOT NULL,
                created_at_ticks           BIGINT        NOT NULL,
                completed_at_ticks         BIGINT,
                lease_expires_at_ticks     BIGINT        NOT NULL,
                expires_at_ticks           BIGINT        NOT NULL,
                response_status_code       INT,
                response_headers_json      NVARCHAR(MAX),
                response_body_base64       NVARCHAR(MAX),
                response_content_type      NVARCHAR(256),
                response_body_truncated    INT           NOT NULL DEFAULT 0
            )
            """,
        _ => throw new InvalidOperationException($"Unknown SqlProvider: {_options.Provider}"),
    };

    private string BuildCleanupSql(long nowTicks) => _options.Provider switch
    {
        SqlProvider.SqlServer =>
            $"DELETE TOP({_options.CleanupBatchSize}) FROM {_options.TableName} WHERE expires_at_ticks < {nowTicks}",
        SqlProvider.PostgreSql =>
            $"DELETE FROM {_options.TableName} WHERE storage_key IN (SELECT storage_key FROM {_options.TableName} WHERE expires_at_ticks < {nowTicks} LIMIT {_options.CleanupBatchSize})",
        _ =>
            $"DELETE FROM {_options.TableName} WHERE storage_key IN (SELECT storage_key FROM {_options.TableName} WHERE expires_at_ticks < {nowTicks} LIMIT {_options.CleanupBatchSize})",
    };

    private static IdempotencyEntry MapToEntry(SqlRow row)
    {
        CompletedResponse? response = null;
        if (row.ResponseStatusCode.HasValue)
        {
            var headers = row.ResponseHeadersJson is not null
                ? JsonSerializer.Deserialize(
                    row.ResponseHeadersJson,
                    SqlHeadersJsonContext.Default.DictionaryStringStringArray)
                  ?? new Dictionary<string, string[]>()
                : new Dictionary<string, string[]>();

            var body = row.ResponseBodyBase64 is not null
                ? Convert.FromBase64String(row.ResponseBodyBase64)
                : [];

            response = new CompletedResponse
            {
                StatusCode = row.ResponseStatusCode.Value,
                Headers = headers,
                Body = body,
                ContentType = row.ResponseContentType,
                BodyTruncated = row.ResponseBodyTruncated,
            };
        }

        return new IdempotencyEntry
        {
            State = (IdempotencyState)row.State,
            Fingerprint = new RequestFingerprint(Convert.FromHexString(row.FingerprintHex)),
            CreatedAt = new DateTimeOffset(row.CreatedAtTicks, TimeSpan.Zero),
            CompletedAt = row.CompletedAtTicks.HasValue
                ? new DateTimeOffset(row.CompletedAtTicks.Value, TimeSpan.Zero)
                : null,
            LeaseExpiresAt = new DateTimeOffset(row.LeaseExpiresAtTicks, TimeSpan.Zero),
            ExpiresAt = new DateTimeOffset(row.ExpiresAtTicks, TimeSpan.Zero),
            Response = response,
        };
    }

    private sealed class SqlRow
    {
        public int State { get; set; }
        public string FingerprintHex { get; set; } = string.Empty;
        public long CreatedAtTicks { get; set; }
        public long? CompletedAtTicks { get; set; }
        public long LeaseExpiresAtTicks { get; set; }
        public long ExpiresAtTicks { get; set; }
        public int? ResponseStatusCode { get; set; }
        public string? ResponseHeadersJson { get; set; }
        public string? ResponseBodyBase64 { get; set; }
        public string? ResponseContentType { get; set; }
        public bool ResponseBodyTruncated { get; set; }
    }

    private static partial class Log
    {
        [LoggerMessage(1000, LogLevel.Error, "TryClaimAsync failed for key {StorageKey}")]
        internal static partial void ClaimFailed(ILogger logger, string storageKey, Exception ex);

        [LoggerMessage(1001, LogLevel.Error, "GetAsync failed for key {StorageKey}")]
        internal static partial void GetFailed(ILogger logger, string storageKey, Exception ex);

        [LoggerMessage(1002, LogLevel.Error, "RenewLeaseAsync failed for key {StorageKey}")]
        internal static partial void RenewLeaseFailed(ILogger logger, string storageKey, Exception ex);

        [LoggerMessage(1003, LogLevel.Error, "CompleteAsync failed for key {StorageKey}")]
        internal static partial void CompleteFailed(ILogger logger, string storageKey, Exception ex);

        [LoggerMessage(1004, LogLevel.Error, "ReleaseAsync failed for key {StorageKey}")]
        internal static partial void ReleaseFailed(ILogger logger, string storageKey, Exception ex);

        [LoggerMessage(1005, LogLevel.Information, "SQL idempotency table '{TableName}' migrated successfully")]
        internal static partial void Migrated(ILogger logger, string tableName);

        [LoggerMessage(1006, LogLevel.Error, "SQL idempotency table migration failed for table '{TableName}'")]
        internal static partial void MigrationFailed(ILogger logger, string tableName, Exception ex);

        [LoggerMessage(1007, LogLevel.Warning, "SQL idempotency store cleanup failed")]
        internal static partial void CleanupFailed(ILogger logger, Exception ex);
    }
}
