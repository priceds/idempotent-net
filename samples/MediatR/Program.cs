using Idempotent;
using Idempotent.Mediator;
using Idempotent.Stores.Memory;

// This sample shows how to wire up IdempotentBehavior with your mediator.
// Works with MediatR 12+, martinothamar's Mediator, or any mediator using
// IPipelineBehavior<TRequest, TResponse>.
//
// Add your mediator package:
//   dotnet add package MediatR
// Then register:
//   services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(Program).Assembly));

var builder = WebApplication.CreateBuilder(args);
builder.Services
    .AddIdempotency()
    .AddMemoryStore();

builder.Services.AddIdempotentBehavior();

// With MediatR (not included in this sample — add MediatR NuGet package):
// builder.Services.AddMediatR(cfg => {
//     cfg.RegisterServicesFromAssembly(typeof(Program).Assembly);
//     cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(IdempotentBehavior<,>));
// });

var app = builder.Build();
app.UseIdempotency();
app.MapPost("/orders", (CreateOrderCommand cmd) =>
    Results.Ok($"Key: {cmd.IdempotencyKey}"));
app.Run();

public sealed record CreateOrderCommand(string Sku, int Quantity, string IdempotencyKey)
    : IIdempotentRequest<OrderResult>
{
    string IIdempotentRequest<OrderResult>.IdempotencyKey => IdempotencyKey;
}

public sealed record OrderResult(Guid Id, string Sku);
