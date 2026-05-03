// Wolverine / message handler sample.
// For full Wolverine integration, add the Wolverine NuGet package and use the
// [Idempotent] attribute on your message handlers.
using Idempotent;
using Idempotent.Stores.Memory;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddIdempotency().AddMemoryStore();

// With Wolverine (not included in this sample — add Wolverine NuGet package):
// builder.Host.UseWolverine(opts => { /* configure */ });

var app = builder.Build();
app.UseIdempotency();

app.MapPost("/webhook", (WebhookPayload payload) =>
    Results.Accepted(value: new { received = payload.EventId }))
  .RequireIdempotency();

app.Run();

internal sealed record WebhookPayload(string EventId, string EventType, string Data);
