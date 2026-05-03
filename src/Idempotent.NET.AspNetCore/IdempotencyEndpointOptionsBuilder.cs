using Idempotent.Internal;

namespace Idempotent;

/// <summary>Fluent builder for per-endpoint idempotency options overrides.</summary>
public sealed class IdempotencyEndpointOptionsBuilder
{
    private TimeSpan? _ttl;
    private ConflictPolicy? _conflictPolicy;
    private bool _requireKey = true;
    private readonly List<string> _excludeFromFingerprint = [];

    /// <summary>Overrides the TTL for entries created at this endpoint.</summary>
    public IdempotencyEndpointOptionsBuilder WithTtl(TimeSpan ttl)
    {
        _ttl = ttl;
        return this;
    }

    /// <summary>Overrides the conflict policy for this endpoint.</summary>
    public IdempotencyEndpointOptionsBuilder WithConflictPolicy(ConflictPolicy policy)
    {
        _conflictPolicy = policy;
        return this;
    }

    /// <summary>Sets whether the Idempotency-Key header is required for this endpoint.</summary>
    public IdempotencyEndpointOptionsBuilder RequireKey(bool require = true)
    {
        _requireKey = require;
        return this;
    }

    /// <summary>Excludes a JSON body field from fingerprint computation for this endpoint.</summary>
    public IdempotencyEndpointOptionsBuilder ExcludeFromFingerprint(string field)
    {
        _excludeFromFingerprint.Add(field);
        return this;
    }

    internal IdempotencyEndpointOverride Build() => new()
    {
        Ttl = _ttl,
        ConflictPolicy = _conflictPolicy,
        RequireKey = _requireKey,
        ExcludeFromFingerprint = _excludeFromFingerprint.AsReadOnly(),
    };
}
