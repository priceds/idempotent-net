namespace Idempotent.Internal;

internal sealed class IdempotencyEndpointOverride
{
    public TimeSpan? Ttl { get; init; }
    public ConflictPolicy? ConflictPolicy { get; init; }
    public bool RequireKey { get; init; } = true;
    public IReadOnlyList<string> ExcludeFromFingerprint { get; init; } = [];
}
