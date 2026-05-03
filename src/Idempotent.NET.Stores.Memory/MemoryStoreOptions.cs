namespace Idempotent.Stores.Memory;

/// <summary>
/// Configuration options for <see cref="MemoryIdempotencyStore"/>.
/// </summary>
public sealed class MemoryStoreOptions
{
    /// <summary>
    /// Gets or sets the interval at which the background purger removes expired entries.
    /// Defaults to 60 seconds.
    /// </summary>
    public TimeSpan PurgeInterval { get; set; } = TimeSpan.FromSeconds(60);
}
