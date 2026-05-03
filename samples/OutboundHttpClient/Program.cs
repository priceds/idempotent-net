using Idempotent;
using Idempotent.Http;
using Idempotent.Stores.Memory;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddIdempotency().AddMemoryStore();

// Configure HttpClient with idempotency handler for outbound retries.
builder.Services
    .AddHttpClient("payments")
    .AddIdempotency();

var app = builder.Build();
app.UseIdempotency();

app.MapPost("/charge", async (ChargeRequest req, IHttpClientFactory factory) =>
{
    // Every retry of this POST to the payment provider reuses the same Idempotency-Key.
    using var client = factory.CreateClient("payments");
    // await client.PostAsJsonAsync("https://payments.example.com/charge", req);
    await Task.Yield();
    return Results.Ok(new { id = Guid.NewGuid(), amount = req.Amount });
});

app.Run();

internal sealed record ChargeRequest(decimal Amount, string Currency);
