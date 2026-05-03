using System.Text.Json.Serialization;
using Idempotent;
using Idempotent.Stores.Memory;

var builder = WebApplication.CreateSlimBuilder(args);

builder.Services.ConfigureHttpJsonOptions(opts =>
    opts.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default));

builder.Services.AddIdempotency().AddMemoryStore();

var app = builder.Build();
app.UseIdempotency();

app.MapPost("/orders", (CreateOrderRequest req) =>
    TypedResults.Created(
        $"/orders/{Guid.NewGuid()}",
        new OrderResponse(Guid.NewGuid(), req.Sku, req.Quantity)))
   .RequireIdempotency();

app.MapGet("/health", () => Results.Ok("healthy"));

app.Run();

[JsonSerializable(typeof(CreateOrderRequest))]
[JsonSerializable(typeof(OrderResponse))]
internal sealed partial class AppJsonContext : JsonSerializerContext { }

internal sealed record CreateOrderRequest(string Sku, int Quantity);
internal sealed record OrderResponse(Guid Id, string Sku, int Quantity);
