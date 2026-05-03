namespace Idempotent.Internal;

internal sealed class IdempotencyEndpointMetadata : IIdempotencyEndpointMetadata
{
    public IdempotencyEndpointOverride Override { get; }

    public IdempotencyEndpointMetadata(IdempotencyEndpointOverride @override) => Override = @override;
}
