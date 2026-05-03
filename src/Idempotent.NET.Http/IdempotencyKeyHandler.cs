using Microsoft.Extensions.Options;

namespace Idempotent.Http;

/// <summary>
/// A <see cref="DelegatingHandler"/> that automatically injects an <c>Idempotency-Key</c>
/// header into outbound requests.  On Polly retries, the same key is reused because the
/// original <see cref="HttpRequestMessage"/> instance is forwarded unchanged.
/// </summary>
public sealed class IdempotencyKeyHandler : DelegatingHandler
{
    /// <summary>
    /// The key used to store and retrieve the generated idempotency key value in
    /// <see cref="HttpRequestMessage.Options"/>.
    /// </summary>
    internal static readonly HttpRequestOptionsKey<string> OptionKey =
        new("Idempotent.IdempotencyKey");

    private readonly HttpClientIdempotencyOptions _options;

    /// <summary>
    /// Initializes a new instance of <see cref="IdempotencyKeyHandler"/>.
    /// </summary>
    /// <param name="options">Options that control key generation and header injection.</param>
    public IdempotencyKeyHandler(IOptions<HttpClientIdempotencyOptions> options)
    {
        _options = (options ?? throw new ArgumentNullException(nameof(options))).Value;
    }

    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (_options.ApplyToMethods.Contains(request.Method))
        {
            if (!request.Options.TryGetValue(OptionKey, out var idempotencyKey) ||
                string.IsNullOrEmpty(idempotencyKey))
            {
                idempotencyKey = Guid.NewGuid().ToString("D");
                request.Options.Set(OptionKey, idempotencyKey);
            }

            request.Headers.Remove(_options.HeaderName);
            request.Headers.TryAddWithoutValidation(_options.HeaderName, idempotencyKey);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
