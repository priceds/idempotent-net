using System.Diagnostics;

namespace Idempotent.Telemetry;

/// <summary>
/// Provides the shared <see cref="ActivitySource"/> and well-known tag/value constants used
/// throughout Idempotent.NET for OpenTelemetry tracing.
/// </summary>
public static class IdempotencyActivity
{
    /// <summary>
    /// The <see cref="ActivitySource"/> used to create spans for idempotency operations.
    /// Consumers must subscribe to <c>"Idempotent.NET"</c> in their OpenTelemetry
    /// configuration.
    /// </summary>
    public static readonly ActivitySource Source = new("Idempotent.NET", "0.1.0");

    /// <summary>The name of the activity source ("Idempotent.NET").</summary>
    public const string SourceName = "Idempotent.NET";

    /// <summary>Tag name that records the outcome of the idempotency check.</summary>
    public const string OutcomeTag = "idempotency.outcome";

    /// <summary>Tag name that records the hashed idempotency key (never the raw value).</summary>
    public const string KeyHashTag = "idempotency.key.hash";

    /// <summary>Tag name that records the store implementation in use.</summary>
    public const string StoreTag = "idempotency.store";

    /// <summary>
    /// Tag name that records whether this response is a replay of a previously stored
    /// result.
    /// </summary>
    public const string ReplayedTag = "idempotency.replayed";

    /// <summary>
    /// <see cref="OutcomeTag"/> value when the request is being processed for the first
    /// time.
    /// </summary>
    public const string OutcomeFirst = "first";

    /// <summary>
    /// <see cref="OutcomeTag"/> value when a stored response is being replayed to the
    /// client.
    /// </summary>
    public const string OutcomeReplay = "replay";

    /// <summary>
    /// <see cref="OutcomeTag"/> value when the request was rejected because the original
    /// is still in-flight.
    /// </summary>
    public const string OutcomeConflict = "conflict";

    /// <summary>
    /// <see cref="OutcomeTag"/> value when the request was rejected because the fingerprint
    /// did not match the stored entry.
    /// </summary>
    public const string OutcomeMismatch = "mismatch";
}
