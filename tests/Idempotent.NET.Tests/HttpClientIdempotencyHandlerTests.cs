using Idempotent.Http;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace Idempotent.Tests;

public sealed class HttpClientIdempotencyHandlerTests
{
    [Fact]
    public async Task SendAsync_Post_GeneratesKey_AndStoresHeader()
    {
        using var inner = new RecordingHandler();
        using var invoker = CreateInvoker(inner);
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://example.test/orders");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK);
        inner.SeenKeys.Count.ShouldBe(1);
        Guid.TryParse(inner.SeenKeys[0], out _).ShouldBeTrue();
    }

    [Fact]
    public async Task SendAsync_ReusedRequest_ReusesSameKey()
    {
        using var inner = new RecordingHandler();
        using var invoker = CreateInvoker(inner);
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://example.test/orders");

        using var first = await invoker.SendAsync(request, CancellationToken.None);
        using var second = await invoker.SendAsync(request, CancellationToken.None);

        inner.SeenKeys.Count.ShouldBe(2);
        inner.SeenKeys[0].ShouldBe(inner.SeenKeys[1]);
    }

    [Fact]
    public async Task SendAsync_Get_DoesNotAttachHeaderByDefault()
    {
        using var inner = new RecordingHandler();
        using var invoker = CreateInvoker(inner);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/orders");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK);
        inner.SeenKeys.ShouldBeEmpty();
    }

    private static HttpMessageInvoker CreateInvoker(HttpMessageHandler inner)
    {
        var handler = new IdempotencyKeyHandler(Options.Create(new HttpClientIdempotencyOptions()))
        {
            InnerHandler = inner,
        };

        return new HttpMessageInvoker(handler, disposeHandler: true);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> SeenKeys { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Headers.TryGetValues("Idempotency-Key", out var values))
            {
                SeenKeys.Add(values.Single());
            }

            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK));
        }
    }
}
