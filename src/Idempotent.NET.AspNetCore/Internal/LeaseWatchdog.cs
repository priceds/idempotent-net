namespace Idempotent.Internal;

/// <summary>
/// Background timer that renews an in-flight lease at a regular interval so that
/// long-running handlers do not lose ownership of their idempotency entry.
/// </summary>
internal sealed class LeaseWatchdog : IAsyncDisposable
{
    private readonly IIdempotencyStore _store;
    private readonly IdempotencyKey _key;
    private readonly TimeSpan _renewalInterval;
    private readonly TimeSpan _leaseDuration;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _task;

    public LeaseWatchdog(
        IIdempotencyStore store,
        IdempotencyKey key,
        IdempotencyOptions opts)
    {
        _store = store;
        _key = key;
        _renewalInterval = opts.LeaseRenewalInterval;
        _leaseDuration = opts.LeaseDuration;
        _task = RunAsync(_cts.Token);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(_renewalInterval, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (ct.IsCancellationRequested)
            {
                break;
            }

            try
            {
                await _store.RenewLeaseAsync(_key, _leaseDuration, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
#pragma warning disable CA1031 // Catch specific exception types
            catch (Exception)
            {
                // Swallow store errors in the watchdog — the main pipeline will handle failures.
            }
#pragma warning restore CA1031
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync().ConfigureAwait(false);

        try
        {
            await _task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // expected on cancel
        }

        _cts.Dispose();
    }
}
