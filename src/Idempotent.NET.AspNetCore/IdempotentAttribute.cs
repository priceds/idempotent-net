namespace Idempotent;

/// <summary>Marks a controller action as requiring idempotency enforcement.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class IdempotentAttribute : Attribute, IIdempotencyEndpointMetadata
{
    /// <summary>Override the TTL for this endpoint (in hours). -1 means use global default.</summary>
    public double TtlHours { get; set; } = -1;

    /// <summary>When true, returns 400 if the Idempotency-Key header is missing.</summary>
    public bool RequireKey { get; set; } = true;
}
