<p align="center">
  <img src="https://raw.githubusercontent.com/priceds/idempotent-net/main/docs/IdemPotentNET.png" alt="Idempotent.NET - idempotency middleware and stores for .NET" width="100%" />
</p>

<p align="center">
  <a href="https://www.nuget.org/packages/Idempotent.NET"><img alt="NuGet" src="https://img.shields.io/nuget/v/Idempotent.NET?color=0aa889&label=NuGet"></a>
  <a href="https://www.nuget.org/packages/Idempotent.NET"><img alt="NuGet downloads" src="https://img.shields.io/nuget/dt/Idempotent.NET?color=2563eb"></a>
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8.0-512bd4">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512bd4">
  <img alt="License" src="https://img.shields.io/badge/license-MIT-0f172a">
</p>

# Idempotent.NET

**Idempotent.NET** gives ASP.NET Core APIs a Stripe-style idempotency layer: a client sends one `Idempotency-Key`, the first request executes, and safe retries receive the stored result instead of running the side effect again.

It is built for the messy part of real systems: mobile retries, load balancers, client timeouts, queue redelivery, double-clicks, and services that must not create the same payment, order, booking, or command twice.

## Install

```bash
dotnet add package Idempotent.NET
```

Add a durable store when the app runs on more than one node:

```bash
dotnet add package Idempotent.NET.Stores.Redis
dotnet add package Idempotent.NET.Stores.Sql
dotnet add package Idempotent.NET.Stores.EntityFrameworkCore
```

## Minimal API

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddIdempotency()
    .AddMemoryStore();

var app = builder.Build();

app.UseIdempotency();

app.MapPost("/orders", (CreateOrder request) =>
        Results.Created($"/orders/{request.Id}", request))
    .RequireIdempotency();

app.Run();
```

Send an `Idempotency-Key` header with unsafe requests:

```http
POST /orders HTTP/1.1
Idempotency-Key: 7f36df0d-a8e8-4b9f-a673-cbc90f11b9f4
Content-Type: application/json

{ "sku": "coffee", "quantity": 2 }
```

The first request claims the key and stores the status code, headers, body, and fingerprint. A retry with the same key and same request fingerprint gets the cached response. A retry with the same key but different request content is rejected as a conflict.

## Controllers

```csharp
[ApiController]
[Route("orders")]
public sealed class OrdersController : ControllerBase
{
    [HttpPost]
    [Idempotent]
    public IActionResult Create(CreateOrder request) =>
        Created($"/orders/{request.Id}", request);
}
```

Register the middleware once:

```csharp
builder.Services.AddIdempotency().AddMemoryStore();
app.UseIdempotency();
```

## Stores

| Store | Package | Use it for |
|---|---|---|
| Memory | `Idempotent.NET` / `Idempotent.NET.Stores.Memory` | Local development, tests, single-node services |
| Redis | `Idempotent.NET.Stores.Redis` | Low-latency shared state across many API nodes |
| SQL | `Idempotent.NET.Stores.Sql` | PostgreSQL, SQL Server, or SQLite without EF Core |
| EF Core | `Idempotent.NET.Stores.EntityFrameworkCore` | Apps that want idempotency rows inside an existing `DbContext` |

### Redis

```csharp
builder.Services
    .AddIdempotency()
    .AddRedisStore(options =>
    {
        options.Configuration = builder.Configuration.GetConnectionString("Redis")!;
        options.KeyPrefix = "orders-api:";
    });
```

### SQL

```csharp
builder.Services
    .AddIdempotency()
    .AddSqlStore(options =>
    {
        options.Provider = SqlProvider.PostgreSql;
        options.ConnectionString = builder.Configuration.GetConnectionString("Postgres")!;
    });
```

### EF Core

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    modelBuilder.AddIdempotencyKeys();
}
```

## How It Works

```text
new key
  -> claim as InFlight
  -> execute handler
  -> store response + fingerprint + TTL
  -> replay later identical requests

duplicate in-flight key
  -> return conflict or wait, based on options

duplicate completed key with a different fingerprint
  -> reject as fingerprint mismatch
```

Storage keys are SHA-256 hashes of the client key, scope, HTTP method, and path. The raw client key is never interpolated into SQL and is not used directly as a Redis key.

## Beyond HTTP

MediatR pipeline behavior:

```csharp
builder.Services.AddIdempotentBehavior();
```

Outbound HTTP key injection:

```csharp
builder.Services.AddHttpClient("payments")
    .AddIdempotencyKeyHandler();
```

## Benchmarks

BenchmarkDotNet `ShortRun` on Windows 11, .NET SDK `10.0.103`, runtime `.NET 10.0.7`, x64 RyuJIT AVX2.

| Method | Mean | Allocated |
|---|---:|---:|
| `ComputeStorageKey` | 436.7 ns | 600 B |
| `TryClaim_NewKey` | 2,563.4 ns | 1008 B |
| `TryClaim_AlreadyCompleted` | 580.4 ns | 752 B |
| `TryClaim_AlreadyInFlight` | 627.5 ns | 752 B |
| `GetAsync_Completed` | 492.1 ns | 736 B |
| `GetAsync_Missing` | 440.1 ns | 592 B |

Run them locally:

```bash
dotnet run -c Release --project benchmarks/Idempotent.NET.Benchmarks
```

## Packages

| Package | Purpose |
|---|---|
| `Idempotent.NET` | Main package with ASP.NET Core integration and memory store |
| `Idempotent.NET.Core` | Abstractions, keys, fingerprints, responses, and store contracts |
| `Idempotent.NET.AspNetCore` | Middleware, endpoint filters, and `[Idempotent]` |
| `Idempotent.NET.Stores.Memory` | In-process store |
| `Idempotent.NET.Stores.Redis` | Redis-backed distributed store |
| `Idempotent.NET.Stores.Sql` | Raw ADO.NET store for SQL Server, PostgreSQL, and SQLite |
| `Idempotent.NET.Stores.EntityFrameworkCore` | EF Core-backed store |
| `Idempotent.NET.Mediator` | MediatR request pipeline behavior |
| `Idempotent.NET.Http` | Outbound `HttpClient` idempotency-key handler |
| `Idempotent.NET.SourceGenerators` | Source generator support |

## Samples

The `samples/` folder includes runnable Minimal API, controller, MediatR, Wolverine, outbound HTTP, and inbox examples.

## License

MIT
