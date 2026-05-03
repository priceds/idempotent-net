// Inbox pattern sample — deduplicating message broker events with Idempotent.NET.
// For full MassTransit integration, add MassTransit NuGet packages.
using System.Security.Cryptography;
using System.Text;
using Idempotent;
using Idempotent.Stores.Memory;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddIdempotency().AddMemoryStore();

// With MassTransit (not included in this sample — add MassTransit NuGet package):
// builder.Services.AddMassTransit(x => {
//     x.AddConsumer<OrderCreatedConsumer>();
//     x.UsingRabbitMq((ctx, cfg) => cfg.ConfigureEndpoints(ctx));
// });

var app = builder.Build();
app.UseIdempotency();
app.MapGet("/health", () => "ok");
app.Run();

// Example consumer using IIdempotencyStore directly for inbox dedup.
internal sealed class OrderCreatedConsumer
{
    private readonly IIdempotencyStore _store;

    public OrderCreatedConsumer(IIdempotencyStore store) => _store = store;

    public async Task Consume(OrderCreatedEvent message, CancellationToken ct)
    {
        var key = new IdempotencyKey(message.MessageId, "consumer", "CONSUME", "OrderCreated");
        var fp = new RequestFingerprint(SHA256.HashData(
            Encoding.UTF8.GetBytes(message.MessageId)));

        var result = await _store.TryClaimAsync(key, fp, TimeSpan.FromMinutes(5), ct);
        if (result.Outcome != ClaimOutcome.Claimed)
            return;

        try
        {
            // Process the message here...
            await _store.CompleteAsync(
                key,
                new CompletedResponse
                {
                    StatusCode = 200,
                    Headers = new Dictionary<string, string[]>(),
                    Body = [],
                },
                TimeSpan.FromHours(24),
                ct);
        }
        catch
        {
            await _store.ReleaseAsync(key, ct);
            throw;
        }
    }
}

internal sealed record OrderCreatedEvent(string MessageId, string OrderId, decimal Amount);
