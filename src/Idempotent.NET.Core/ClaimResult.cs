namespace Idempotent;

/// <summary>
/// The result returned by <see cref="IIdempotencyStore.TryClaimAsync"/>.
/// </summary>
/// <param name="Outcome">
/// Describes whether the caller successfully claimed the entry or whether it already
/// exists in some state.
/// </param>
/// <param name="ExistingEntry">
/// The existing <see cref="IdempotencyEntry"/> when <paramref name="Outcome"/> is
/// <see cref="ClaimOutcome.AlreadyInFlight"/>, <see cref="ClaimOutcome.AlreadyCompleted"/>,
/// or <see cref="ClaimOutcome.FingerprintMismatch"/>; otherwise <see langword="null"/>.
/// </param>
public readonly record struct ClaimResult(ClaimOutcome Outcome, IdempotencyEntry? ExistingEntry);
