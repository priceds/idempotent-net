using System.Globalization;
using Idempotent.Conformance;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace Idempotent.Stores.Sql.Tests;

public sealed class SqliteStoreConformanceTests : StoreConformanceTests<SqlIdempotencyStore>
{
    private readonly Dictionary<SqlIdempotencyStore, SqliteConnection> _anchors = [];

    protected override SqlIdempotencyStore CreateStore(FakeTimeProvider timeProvider)
    {
        var dataSource = $"idem-{Guid.NewGuid():N}";
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dataSource,
            Mode = SqliteOpenMode.Memory,
            Cache = SqliteCacheMode.Shared,
        }.ToString();

        var anchor = new SqliteConnection(connectionString);
        anchor.Open();

        var store = new SqlIdempotencyStore(
            new SqlStoreOptions
            {
                Provider = SqlProvider.Sqlite,
                ConnectionString = connectionString,
                TableName = "idempotency_keys",
            },
            timeProvider,
            NullLogger<SqlIdempotencyStore>.Instance);

        store.EnsureMigratedAsync(CancellationToken.None).GetAwaiter().GetResult();
        _anchors[store] = anchor;
        return store;
    }

    protected override void DisposeStore(SqlIdempotencyStore store)
    {
        if (_anchors.Remove(store, out var anchor))
        {
            anchor.Dispose();
        }
    }

    [Fact]
    public async Task EnsureMigratedAsync_IsIdempotent_AndCreatesTable()
    {
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);

        try
        {
            await store.EnsureMigratedAsync(CancellationToken.None);
            await store.EnsureMigratedAsync(CancellationToken.None);

            var count = await CountRowsAsync(store);

            count.ShouldBe(0);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task TryClaimAsync_UsesParameters_ForSqlLikeKeyValues()
    {
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var key = new IdempotencyKey("abc'); DROP TABLE idempotency_keys;--", "scope", "POST", "/orders");
        var fingerprint = MakeFingerprint();

        try
        {
            var result = await store.TryClaimAsync(key, fingerprint, TimeSpan.FromMinutes(1), CancellationToken.None);
            var count = await CountRowsAsync(store);

            result.Outcome.ShouldBe(ClaimOutcome.Claimed);
            count.ShouldBe(1);
        }
        finally
        {
            DisposeStore(store);
        }
    }

    [Fact]
    public async Task DeleteExpiredBatchAsync_RemovesOnlyExpiredRows()
    {
        var timeProvider = new FakeTimeProvider();
        var store = CreateStore(timeProvider);
        var expiredKey = MakeKey("expired");
        var liveKey = MakeKey("live");
        var fingerprint = MakeFingerprint();

        try
        {
            await store.TryClaimAsync(expiredKey, fingerprint, TimeSpan.FromMinutes(1), CancellationToken.None);
            await store.CompleteAsync(expiredKey, MakeResponse(), TimeSpan.FromSeconds(1), CancellationToken.None);

            await store.TryClaimAsync(liveKey, fingerprint, TimeSpan.FromMinutes(1), CancellationToken.None);
            await store.CompleteAsync(liveKey, MakeResponse(), TimeSpan.FromHours(1), CancellationToken.None);

            timeProvider.Advance(TimeSpan.FromSeconds(2));
            await store.DeleteExpiredBatchAsync(timeProvider.GetUtcNow().UtcTicks, CancellationToken.None);

            (await RowExistsAsync(store, expiredKey)).ShouldBeFalse();
            (await RowExistsAsync(store, liveKey)).ShouldBeTrue();
        }
        finally
        {
            DisposeStore(store);
        }
    }

    private async Task<int> CountRowsAsync(SqlIdempotencyStore store)
    {
        await using var command = CreateCommand(store, "SELECT COUNT(*) FROM idempotency_keys");
        return Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private async Task<bool> RowExistsAsync(SqlIdempotencyStore store, IdempotencyKey key)
    {
        await using var command = CreateCommand(
            store,
            "SELECT COUNT(*) FROM idempotency_keys WHERE storage_key = $key");
        command.Parameters.AddWithValue("$key", key.ComputeStorageKey());
        return Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture) == 1;
    }

    private SqliteCommand CreateCommand(SqlIdempotencyStore store, string commandText)
    {
        var connection = _anchors[store];
        var command = connection.CreateCommand();
        command.CommandText = commandText;
        return command;
    }
}
