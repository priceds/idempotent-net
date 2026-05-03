using System.Diagnostics.CodeAnalysis;

namespace Idempotent;

/// <summary>Marker interface for idempotency endpoint metadata.</summary>
[SuppressMessage("Design", "CA1040:Avoid empty interfaces",
    Justification = "This is an intentional marker interface used for endpoint metadata discovery.")]
public interface IIdempotencyEndpointMetadata { }
