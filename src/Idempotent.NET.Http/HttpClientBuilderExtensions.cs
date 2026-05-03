using Microsoft.Extensions.DependencyInjection;

namespace Idempotent.Http;

/// <summary>
/// Extension methods for adding idempotency to <see cref="IHttpClientBuilder"/> pipelines.
/// </summary>
public static class HttpClientBuilderExtensions
{
    /// <summary>
    /// Adds <see cref="IdempotencyKeyHandler"/> to the named <see cref="HttpClient"/> pipeline,
    /// automatically injecting an <c>Idempotency-Key</c> header on qualifying requests and
    /// reusing the same key across Polly retries.
    /// </summary>
    /// <param name="builder">The HTTP client builder.</param>
    /// <param name="configure">Optional action to configure <see cref="HttpClientIdempotencyOptions"/>.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static IHttpClientBuilder AddIdempotency(
        this IHttpClientBuilder builder,
        Action<HttpClientIdempotencyOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (configure is not null)
        {
            builder.Services.Configure(configure);
        }
        else
        {
            builder.Services.AddOptions<HttpClientIdempotencyOptions>();
        }

        builder.AddHttpMessageHandler<IdempotencyKeyHandler>();
        builder.Services.AddTransient<IdempotencyKeyHandler>();

        return builder;
    }
}
