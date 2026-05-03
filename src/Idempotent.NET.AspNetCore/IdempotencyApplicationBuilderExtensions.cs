using Microsoft.AspNetCore.Builder;

namespace Idempotent;

/// <summary>
/// Extension methods for adding the idempotency middleware to the ASP.NET Core request pipeline.
/// </summary>
public static class IdempotencyApplicationBuilderExtensions
{
    /// <summary>
    /// Adds <see cref="IdempotencyMiddleware"/> to the request pipeline.
    /// Must be called after <c>UseRouting()</c> so that endpoint metadata is available.
    /// </summary>
    public static IApplicationBuilder UseIdempotency(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseMiddleware<IdempotencyMiddleware>();
        return app;
    }
}
