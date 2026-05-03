using System.Diagnostics.CodeAnalysis;
using Idempotent.Stores.Memory;
using Microsoft.Extensions.Time.Testing;

namespace Idempotent.Conformance;

/// <summary>
/// Runs the full <see cref="StoreConformanceTests{TStore}"/> suite against
/// <see cref="MemoryIdempotencyStore"/>.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
    Justification = "xUnit v3 discovers and instantiates test classes via reflection.")]
[SuppressMessage("Design", "CA1515:Consider making public types internal",
    Justification = "xUnit v3 requires public test classes for discovery.")]
public sealed class MemoryStoreConformanceTests : StoreConformanceTests<MemoryIdempotencyStore>
{
    /// <inheritdoc/>
    protected override MemoryIdempotencyStore CreateStore(FakeTimeProvider timeProvider)
        => new(timeProvider);

    /// <inheritdoc/>
    protected override void DisposeStore(MemoryIdempotencyStore store)
        => store.Dispose();
}
