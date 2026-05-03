using System.Diagnostics.CodeAnalysis;

namespace Idempotent.Conformance.Helpers;

/// <summary>
/// Tracks how many times a simulated request handler was invoked.
/// Used in conformance tests that verify exactly-once execution semantics.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
    Justification = "FakeHandlerTracker is instantiated by concrete store test classes in Phase 3+.")]
internal sealed class FakeHandlerTracker
{
    private int _invocationCount;

    /// <summary>Gets the total number of times <see cref="InvokeAsync"/> has been called.</summary>
    public int InvocationCount => _invocationCount;

    /// <summary>
    /// Simulates invoking the handler.  Increments <see cref="InvocationCount"/> atomically.
    /// </summary>
    public ValueTask InvokeAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        Interlocked.Increment(ref _invocationCount);
        return ValueTask.CompletedTask;
    }

    /// <summary>Resets the invocation counter to zero.</summary>
    public void Reset() => Interlocked.Exchange(ref _invocationCount, 0);
}
