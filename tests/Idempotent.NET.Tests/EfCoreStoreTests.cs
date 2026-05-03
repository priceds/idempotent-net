using System.Security.Cryptography;
using Idempotent.Stores.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace Idempotent.Tests;

public sealed class EfCoreStoreTests
{
    [Fact]
    public void AddIdempotencyKeys_ConfiguresPrimaryKey_AndTableName()
    {
        using var db = new TestDbContext(CreateOptions());

        var entity = db.Model.FindEntityType(typeof(IdempotencyKeyEntity));

        entity.ShouldNotBeNull();
        entity!.FindPrimaryKey()!.Properties.Single().Name.ShouldBe(nameof(IdempotencyKeyEntity.StorageKey));
        entity.GetTableName().ShouldBe("idempotency_keys");
    }

    [Fact]
    public async Task Store_ClaimComplete_AndFindAsync_PersistsEntry()
    {
        var options = CreateOptions();
        var time = new FakeTimeProvider();
        var store = new EfCoreIdempotencyStore<TestDbContext>(
            () => new TestDbContext(options),
            time,
            NullLogger<EfCoreIdempotencyStore<TestDbContext>>.Instance);

        var key = new IdempotencyKey("key", "scope", "POST", "/orders");
        var fingerprint = new RequestFingerprint(SHA256.HashData("body"u8.ToArray()));

        var claim = await store.TryClaimAsync(key, fingerprint, TimeSpan.FromMinutes(1), CancellationToken.None);
        await store.CompleteAsync(key, MakeResponse(), TimeSpan.FromHours(1), CancellationToken.None);

        await using var verify = new TestDbContext(options);
        var entity = await verify.Set<IdempotencyKeyEntity>().FindAsync([key.ComputeStorageKey()], CancellationToken.None);
        var missing = await store.GetAsync(new IdempotencyKey("missing", "scope", "POST", "/orders"), CancellationToken.None);

        claim.Outcome.ShouldBe(ClaimOutcome.Claimed);
        entity.ShouldNotBeNull();
        entity!.ResponseStatusCode.ShouldBe(200);
        missing.ShouldBeNull();
    }

    private static DbContextOptions<TestDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase($"idem-{Guid.NewGuid():N}")
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private static CompletedResponse MakeResponse() =>
        new()
        {
            StatusCode = 200,
            Headers = new Dictionary<string, string[]>(),
            Body = "ok"u8.ToArray(),
            ContentType = "text/plain",
        };

    private sealed class TestDbContext : DbContext
    {
        public TestDbContext(DbContextOptions<TestDbContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.AddIdempotencyKeys();
        }
    }
}
