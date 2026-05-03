using System.Text.Json;
using Idempotent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Idempotent.Stores.EntityFrameworkCore;

/// <summary>
/// An <see cref="IIdempotencyStore"/> backed by Entity Framework Core.
/// Works with any EF Core provider. The caller controls the <see cref="DbContext"/> lifetime.
/// </summary>
/// <typeparam name="TContext">The application's <see cref="DbContext"/> type.</typeparam>
public sealed partial class EfCoreIdempotencyStore<TContext> : IIdempotencyStore
    where TContext : DbContext
{
    private readonly Func<TContext> _contextFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<EfCoreIdempotencyStore<TContext>> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="EfCoreIdempotencyStore{TContext}"/>.
    /// </summary>
    /// <param name="contextFactory">Factory delegate that creates a new <typeparamref name="TContext"/>.</param>
    /// <param name="timeProvider">Time provider.</param>
    /// <param name="logger">Logger instance.</param>
    public EfCoreIdempotencyStore(
        Func<TContext> contextFactory,
        TimeProvider timeProvider,
        ILogger<EfCoreIdempotencyStore<TContext>> logger)
    {
        _contextFactory = contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));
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
            using var ctx = _contextFactory();
            using var tx = await ctx.Database
                .BeginTransactionAsync(ct)
                .ConfigureAwait(false);

            var existing = await ctx.Set<IdempotencyKeyEntity>()
                .FindAsync([storageKey], ct)
                .ConfigureAwait(false);

            if (existing is null || existing.ExpiresAtTicks < now.UtcTicks)
            {
                if (existing is not null)
                {
                    ctx.Set<IdempotencyKeyEntity>().Remove(existing);
                }

                ctx.Set<IdempotencyKeyEntity>().Add(CreateInFlightEntity(storageKey, fp, now, leaseExpiry));
                await ctx.SaveChangesAsync(ct).ConfigureAwait(false);
                await tx.CommitAsync(ct).ConfigureAwait(false);
                return new ClaimResult(ClaimOutcome.Claimed, null);
            }

            if (existing.State == (int)IdempotencyState.InFlight)
            {
                if (existing.LeaseExpiresAtTicks < now.UtcTicks)
                {
                    UpdateToInFlight(existing, fp, now, leaseExpiry);
                    await ctx.SaveChangesAsync(ct).ConfigureAwait(false);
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
            throw new StoreUnavailableException("EF Core store TryClaimAsync failed.", ex);
        }
    }

    /// <inheritdoc/>
    public async Task<IdempotencyEntry?> GetAsync(IdempotencyKey key, CancellationToken ct)
    {
        var storageKey = key.ComputeStorageKey();
        var now = _timeProvider.GetUtcNow();

        try
        {
            using var ctx = _contextFactory();
            var entity = await ctx.Set<IdempotencyKeyEntity>()
                .FindAsync([storageKey], ct)
                .ConfigureAwait(false);

            if (entity is null || entity.ExpiresAtTicks < now.UtcTicks)
            {
                return null;
            }

            return MapToEntry(entity);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.GetFailed(_logger, storageKey, ex);
            throw new StoreUnavailableException("EF Core store GetAsync failed.", ex);
        }
    }

    /// <inheritdoc/>
    public async Task RenewLeaseAsync(IdempotencyKey key, TimeSpan additionalLease, CancellationToken ct)
    {
        var storageKey = key.ComputeStorageKey();
        var now = _timeProvider.GetUtcNow();

        try
        {
            using var ctx = _contextFactory();
            var entity = await ctx.Set<IdempotencyKeyEntity>()
                .FindAsync([storageKey], ct)
                .ConfigureAwait(false);

            if (entity is null)
            {
                return;
            }

            entity.LeaseExpiresAtTicks = (now + additionalLease).UtcTicks;
            await ctx.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.RenewLeaseFailed(_logger, storageKey, ex);
            throw new StoreUnavailableException("EF Core store RenewLeaseAsync failed.", ex);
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

        try
        {
            using var ctx = _contextFactory();
            var entity = await ctx.Set<IdempotencyKeyEntity>()
                .FindAsync([storageKey], ct)
                .ConfigureAwait(false);

            if (entity is null)
            {
                return;
            }

            entity.State = response.StatusCode is >= 200 and < 300
                ? (int)IdempotencyState.CompletedSuccess
                : (int)IdempotencyState.CompletedFailure;
            entity.CompletedAtTicks = now.UtcTicks;
            entity.ExpiresAtTicks = (now + ttl).UtcTicks;
            entity.ResponseStatusCode = response.StatusCode;
            entity.ResponseHeadersJson = JsonSerializer.Serialize(
                response.Headers as Dictionary<string, string[]>
                ?? response.Headers.ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
                EfCoreHeadersJsonContext.Default.DictionaryStringStringArray);
            entity.ResponseBodyBase64 = Convert.ToBase64String(response.Body);
            entity.ResponseContentType = response.ContentType;
            entity.ResponseBodyTruncated = response.BodyTruncated;

            await ctx.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.CompleteFailed(_logger, storageKey, ex);
            throw new StoreUnavailableException("EF Core store CompleteAsync failed.", ex);
        }
    }

    /// <inheritdoc/>
    public async Task ReleaseAsync(IdempotencyKey key, CancellationToken ct)
    {
        var storageKey = key.ComputeStorageKey();

        try
        {
            using var ctx = _contextFactory();
            var entity = await ctx.Set<IdempotencyKeyEntity>()
                .FindAsync([storageKey], ct)
                .ConfigureAwait(false);

            if (entity is null)
            {
                return;
            }

            ctx.Set<IdempotencyKeyEntity>().Remove(entity);
            await ctx.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.ReleaseFailed(_logger, storageKey, ex);
            throw new StoreUnavailableException("EF Core store ReleaseAsync failed.", ex);
        }
    }

    private static IdempotencyKeyEntity CreateInFlightEntity(
        string storageKey, RequestFingerprint fp, DateTimeOffset now, DateTimeOffset leaseExpiry) =>
        new()
        {
            StorageKey = storageKey,
            State = (int)IdempotencyState.InFlight,
            FingerprintHex = fp.ToHexString(),
            CreatedAtTicks = now.UtcTicks,
            LeaseExpiresAtTicks = leaseExpiry.UtcTicks,
            ExpiresAtTicks = DateTimeOffset.MaxValue.UtcTicks,
        };

    private static void UpdateToInFlight(
        IdempotencyKeyEntity entity, RequestFingerprint fp, DateTimeOffset now, DateTimeOffset leaseExpiry)
    {
        entity.State = (int)IdempotencyState.InFlight;
        entity.FingerprintHex = fp.ToHexString();
        entity.CreatedAtTicks = now.UtcTicks;
        entity.CompletedAtTicks = null;
        entity.LeaseExpiresAtTicks = leaseExpiry.UtcTicks;
        entity.ExpiresAtTicks = DateTimeOffset.MaxValue.UtcTicks;
        entity.ResponseStatusCode = null;
        entity.ResponseHeadersJson = null;
        entity.ResponseBodyBase64 = null;
        entity.ResponseContentType = null;
        entity.ResponseBodyTruncated = false;
    }

    private static IdempotencyEntry MapToEntry(IdempotencyKeyEntity entity)
    {
        CompletedResponse? response = null;
        if (entity.ResponseStatusCode.HasValue)
        {
            var headers = entity.ResponseHeadersJson is not null
                ? JsonSerializer.Deserialize(
                    entity.ResponseHeadersJson,
                    EfCoreHeadersJsonContext.Default.DictionaryStringStringArray)
                  ?? new Dictionary<string, string[]>()
                : new Dictionary<string, string[]>();

            var body = entity.ResponseBodyBase64 is not null
                ? Convert.FromBase64String(entity.ResponseBodyBase64)
                : [];

            response = new CompletedResponse
            {
                StatusCode = entity.ResponseStatusCode.Value,
                Headers = headers,
                Body = body,
                ContentType = entity.ResponseContentType,
                BodyTruncated = entity.ResponseBodyTruncated,
            };
        }

        return new IdempotencyEntry
        {
            State = (IdempotencyState)entity.State,
            Fingerprint = new RequestFingerprint(Convert.FromHexString(entity.FingerprintHex)),
            CreatedAt = new DateTimeOffset(entity.CreatedAtTicks, TimeSpan.Zero),
            CompletedAt = entity.CompletedAtTicks.HasValue
                ? new DateTimeOffset(entity.CompletedAtTicks.Value, TimeSpan.Zero)
                : null,
            LeaseExpiresAt = new DateTimeOffset(entity.LeaseExpiresAtTicks, TimeSpan.Zero),
            ExpiresAt = new DateTimeOffset(entity.ExpiresAtTicks, TimeSpan.Zero),
            Response = response,
        };
    }

    private static partial class Log
    {
        [LoggerMessage(1100, LogLevel.Error, "TryClaimAsync failed for key {StorageKey}")]
        internal static partial void ClaimFailed(ILogger logger, string storageKey, Exception ex);

        [LoggerMessage(1101, LogLevel.Error, "GetAsync failed for key {StorageKey}")]
        internal static partial void GetFailed(ILogger logger, string storageKey, Exception ex);

        [LoggerMessage(1102, LogLevel.Error, "RenewLeaseAsync failed for key {StorageKey}")]
        internal static partial void RenewLeaseFailed(ILogger logger, string storageKey, Exception ex);

        [LoggerMessage(1103, LogLevel.Error, "CompleteAsync failed for key {StorageKey}")]
        internal static partial void CompleteFailed(ILogger logger, string storageKey, Exception ex);

        [LoggerMessage(1104, LogLevel.Error, "ReleaseAsync failed for key {StorageKey}")]
        internal static partial void ReleaseFailed(ILogger logger, string storageKey, Exception ex);
    }
}
