using System.Diagnostics.CodeAnalysis;
using Idempotent;
using Idempotent.Stores.Memory;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace Idempotent.Integration.Tests.TestApp;

/// <summary>
/// WebApplicationFactory that spins up a minimal in-process ASP.NET Core host for
/// integration testing the idempotency middleware + memory store stack.
/// </summary>
[SuppressMessage("Design", "CA1515:Consider making public types internal",
    Justification = "WebApplicationFactory<T> requires TEntryPoint to be accessible.")]
internal sealed class TestWebAppFactory : WebApplicationFactory<TestProgram>
{
    protected override IHostBuilder CreateHostBuilder()
    {
        return Host.CreateDefaultBuilder()
            .ConfigureWebHostDefaults(webBuilder =>
            {
                webBuilder.UseTestServer();
                webBuilder.UseContentRoot(Directory.GetCurrentDirectory());
                webBuilder.ConfigureServices(ConfigureServices);
                webBuilder.Configure(Configure);
            });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        // Override the content root after WAF sets it to a solution-relative path that may not exist
        builder.ConfigureWebHost(webBuilder =>
        {
            var contentRoot = AppContext.BaseDirectory;
            webBuilder.UseContentRoot(contentRoot);
        });

        return base.CreateHost(builder);
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<TimeProvider>(new FakeTimeProvider());
        services.AddIdempotency();
        services.AddMemoryIdempotencyStore();
        services.AddRouting();
    }

    private static void Configure(IApplicationBuilder app)
    {
        app.UseRouting();
        app.UseIdempotency();
        app.UseEndpoints(ConfigureEndpoints);
    }

    private static void ConfigureEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/orders", async context =>
        {
            context.Response.StatusCode = 200;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(@"{""orderId"":""order-1""}");
        }).RequireIdempotency();

        endpoints.MapPost("/orders/created", async context =>
        {
            context.Response.StatusCode = 201;
            context.Response.ContentType = "application/json";
            context.Response.Headers["Location"] = "/orders/99";
            await context.Response.WriteAsync(@"{""id"":99}");
        }).RequireIdempotency();

        endpoints.MapPost("/orders/fail", async context =>
        {
            context.Response.StatusCode = 500;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(@"{""error"":""internal server error""}");
        }).RequireIdempotency();

        endpoints.MapPost("/orders/clienterror", async context =>
        {
            context.Response.StatusCode = 422;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(@"{""error"":""unprocessable entity""}");
        }).RequireIdempotency();

        endpoints.MapPost("/passthrough", async context =>
        {
            context.Response.StatusCode = 200;
            await context.Response.WriteAsync("ok");
        });

        endpoints.MapGet("/data", async context =>
        {
            context.Response.StatusCode = 200;
            await context.Response.WriteAsync("data");
        });

        endpoints.MapPost("/orders/optional-key", async context =>
        {
            context.Response.StatusCode = 200;
            await context.Response.WriteAsync("ok");
        }).RequireIdempotency(o => o.RequireKey(false));
    }
}
