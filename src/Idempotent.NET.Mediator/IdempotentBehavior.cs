using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Idempotent;
using Microsoft.Extensions.Options;

namespace Idempotent.Mediator;

/// <summary>
/// Pipeline behavior that adds idempotency deduplication to any mediator supporting
/// <c>IPipelineBehavior&lt;TRequest, TResponse&gt;</c> (MediatR 12+, martinothamar's Mediator).
/// Register as an open-generic transient using
/// <see cref="MediatorIdempotencyServiceCollectionExtensions.AddIdempotentBehavior"/>.
/// </summary>
/// <typeparam name="TRequest">The mediator request type, must implement <see cref="IIdempotentRequest{TResponse}"/>.</typeparam>
/// <typeparam name="TResponse">The response type returned by the handler.</typeparam>
public sealed class IdempotentBehavior<TRequest, TResponse>
    where TRequest : IIdempotentRequest<TResponse>
{
    private readonly IIdempotencyStore _store;
    private readonly IdempotencyOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly JsonSerializerOptions? _jsonOptions;

    /// <summary>
    /// Initializes a new instance of <see cref="IdempotentBehavior{TRequest, TResponse}"/>.
    /// </summary>
    /// <param name="store">The idempotency store.</param>
    /// <param name="options">Global idempotency options.</param>
    /// <param name="timeProvider">Time provider.</param>
    /// <param name="jsonOptions">
    /// Optional <see cref="JsonSerializerOptions"/> for serialising and deserialising
    /// <typeparamref name="TResponse"/>.  When <see langword="null"/>, default options are used.
    /// </param>
    public IdempotentBehavior(
        IIdempotencyStore store,
        IOptions<IdempotencyOptions> options,
        TimeProvider timeProvider,
        JsonSerializerOptions? jsonOptions = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _options = (options ?? throw new ArgumentNullException(nameof(options))).Value;
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _jsonOptions = jsonOptions;
    }

    /// <summary>
    /// Intercepts the mediator pipeline to deduplicate requests that share the same
    /// idempotency key.
    /// </summary>
    /// <param name="request">The incoming request.</param>
    /// <param name="next">Delegate that invokes the next handler in the pipeline.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The handler response, either freshly computed or replayed from the store.
    /// </returns>
    public async Task<TResponse> Handle(
        TRequest request,
        Func<Task<TResponse>> next,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(next);

        var key = new IdempotencyKey(
            Value: request.IdempotencyKey,
            Scope: "mediator",
            Method: "MEDIATOR",
            Path: typeof(TRequest).Name);

        var fpBytes = SHA256.HashData(
            Encoding.UTF8.GetBytes(request.IdempotencyKey));
        var fp = new RequestFingerprint(fpBytes);

        var claimResult = await _store.TryClaimAsync(key, fp, _options.LeaseDuration, ct)
            .ConfigureAwait(false);

        switch (claimResult.Outcome)
        {
            case ClaimOutcome.AlreadyCompleted:
            {
                var body = claimResult.ExistingEntry?.Response?.Body;
                if (body is { Length: > 0 })
                {
                    var replayed = JsonSerializer.Deserialize<TResponse>(body, _jsonOptions);
                    if (replayed is not null)
                    {
                        return replayed;
                    }
                }

                return await InvokeAndCompleteAsync(key, next, ct).ConfigureAwait(false);
            }

            case ClaimOutcome.AlreadyInFlight:
                throw new ConflictException(key);

            case ClaimOutcome.FingerprintMismatch:
                throw new FingerprintMismatchException(
                    key,
                    claimResult.ExistingEntry!.Fingerprint,
                    fp);

            case ClaimOutcome.Claimed:
                return await InvokeAndCompleteAsync(key, next, ct).ConfigureAwait(false);

            default:
                return await InvokeAndCompleteAsync(key, next, ct).ConfigureAwait(false);
        }
    }

    private async Task<TResponse> InvokeAndCompleteAsync(
        IdempotencyKey key,
        Func<Task<TResponse>> next,
        CancellationToken ct)
    {
        TResponse response;
        try
        {
            response = await next().ConfigureAwait(false);
        }
        catch
        {
            await _store.ReleaseAsync(key, ct).ConfigureAwait(false);
            throw;
        }

        var body = JsonSerializer.SerializeToUtf8Bytes(response, _jsonOptions);
        var stored = new CompletedResponse
        {
            StatusCode = 200,
            Headers = new Dictionary<string, string[]>(),
            Body = body,
            ContentType = "application/json",
            BodyTruncated = false,
        };

        await _store.CompleteAsync(key, stored, _options.DefaultTtl, ct).ConfigureAwait(false);
        return response;
    }
}
