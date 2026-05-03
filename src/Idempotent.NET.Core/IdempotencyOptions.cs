using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Idempotent;

/// <summary>
/// Configuration options that control the behaviour of Idempotent.NET middleware and stores.
/// Register via <c>services.Configure&lt;IdempotencyOptions&gt;(...)</c>.
/// </summary>
public sealed class IdempotencyOptions
{
    /// <summary>
    /// Gets or sets the HTTP request header that carries the client-supplied idempotency
    /// key.  Defaults to <c>"Idempotency-Key"</c>.
    /// </summary>
    public string HeaderName { get; set; } = "Idempotency-Key";

    /// <summary>
    /// Gets or sets how long a completed idempotency entry is retained in the store before
    /// automatic expiration.  Defaults to 24 hours.
    /// </summary>
    public TimeSpan DefaultTtl { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Gets or sets the duration of an in-flight lease.  The handler must complete or
    /// renew the lease within this window to retain ownership.  Defaults to 5 minutes.
    /// </summary>
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets or sets how frequently the lease is renewed while the handler is executing.
    /// Defaults to <see cref="LeaseDuration"/> / 3.
    /// </summary>
    public TimeSpan LeaseRenewalInterval
    {
        get => _leaseRenewalInterval ?? LeaseDuration / 3;
        set => _leaseRenewalInterval = value;
    }

    private TimeSpan? _leaseRenewalInterval;

    /// <summary>
    /// Gets or sets how the middleware behaves when a duplicate request arrives while the
    /// original is still in-flight.  Defaults to <see cref="ConflictPolicy.Reject"/>.
    /// </summary>
    public ConflictPolicy ConflictPolicy { get; set; } = ConflictPolicy.Reject;

    /// <summary>
    /// Gets or sets the maximum time to wait for an in-flight request to complete when
    /// <see cref="ConflictPolicy"/> is <see cref="ConflictPolicy.Wait"/>.
    /// Defaults to 2 seconds.
    /// </summary>
    public TimeSpan ConflictWaitTimeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets or sets the policy that determines whether a previously failed response is
    /// replayed or the handler is re-executed.
    /// Defaults to <see cref="FailureReplayPolicy.ReplayFailure"/>.
    /// </summary>
    public FailureReplayPolicy FailureReplayPolicy { get; set; } = FailureReplayPolicy.ReplayFailure;

    /// <summary>
    /// Gets or sets the policy that determines how the middleware behaves when the store
    /// is unavailable.  Defaults to <see cref="StoreFailurePolicy.FailClosed"/>.
    /// </summary>
    public StoreFailurePolicy StoreFailurePolicy { get; set; } = StoreFailurePolicy.FailClosed;

    /// <summary>
    /// Gets or sets which parts of the request are included in the fingerprint used to
    /// detect mutated replays.  Defaults to <see cref="FingerprintMode.KeyAndBody"/>.
    /// </summary>
    public FingerprintMode FingerprintMode { get; set; } = FingerprintMode.KeyAndBody;

    /// <summary>
    /// Gets or sets the maximum number of bytes that may be buffered from the request body
    /// for idempotency processing.  Requests exceeding this limit are rejected.
    /// Defaults to 1 MiB.
    /// </summary>
    public long MaxBufferedRequestBytes { get; set; } = 1 * 1024 * 1024;

    /// <summary>
    /// Gets or sets the maximum number of bytes that may be buffered from the response body
    /// for storage.  Responses exceeding this limit are stored with
    /// <see cref="CompletedResponse.BodyTruncated"/> set to <see langword="true"/>.
    /// Defaults to 4 MiB.
    /// </summary>
    public long MaxBufferedResponseBytes { get; set; } = 4 * 1024 * 1024;

    /// <summary>
    /// Gets or sets the maximum number of bytes read from the request body when computing
    /// the fingerprint.  Defaults to 16 MiB.
    /// </summary>
    public long MaxFingerprintBytes { get; set; } = 16 * 1024 * 1024;

    /// <summary>
    /// Gets or sets the list of response header names that are stripped from
    /// <see cref="CompletedResponse.Headers"/> before storage.
    /// Defaults to <c>["Set-Cookie", "Authorization"]</c>.
    /// </summary>
    [SuppressMessage("Usage", "CA2227:Collection properties should be read only",
        Justification = "Options pattern requires settable collection properties for configuration binding.")]
    public IList<string> SensitiveResponseHeaders { get; set; } =
        new List<string> { "Set-Cookie", "Authorization" };

    /// <summary>
    /// Gets or sets response header names whose values are regenerated on replay rather
    /// than being taken from the stored snapshot.
    /// Defaults to <c>["Date", "X-Request-ID"]</c>.
    /// </summary>
    [SuppressMessage("Usage", "CA2227:Collection properties should be read only",
        Justification = "Options pattern requires settable collection properties for configuration binding.")]
    public IList<string> RegenerateOnReplay { get; set; } =
        new List<string> { "Date", "X-Request-ID" };

    /// <summary>
    /// Gets or sets request header names that are incorporated into the fingerprint in
    /// addition to the body.  Only used when <see cref="FingerprintMode"/> is
    /// <see cref="FingerprintMode.KeyBodyAndHeaders"/>.
    /// Defaults to an empty list.
    /// </summary>
    [SuppressMessage("Usage", "CA2227:Collection properties should be read only",
        Justification = "Options pattern requires settable collection properties for configuration binding.")]
    public IList<string> IncludeHeadersInFingerprint { get; set; } = new List<string>();

    /// <summary>
    /// Gets or sets JSON Pointer paths that are excluded from the fingerprint when the
    /// request body is <c>application/json</c>.
    /// Defaults to an empty list.
    /// </summary>
    [SuppressMessage("Usage", "CA2227:Collection properties should be read only",
        Justification = "Options pattern requires settable collection properties for configuration binding.")]
    public IList<string> ExcludeBodyFieldsFromFingerprint { get; set; } = new List<string>();

    /// <summary>
    /// Gets or sets a delegate that derives the scope string (usually a user or tenant
    /// identifier) from the current <see cref="HttpContext"/>.  The scope is combined with
    /// the raw idempotency key so that different users cannot interfere with each other's
    /// entries.
    /// </summary>
    public Func<HttpContext, ValueTask<string>> ScopeProvider { get; set; } =
        ctx => ValueTask.FromResult(
            ctx.User?.Identity?.IsAuthenticated == true
                ? ctx.User.FindFirstValue("sub")
                  ?? ctx.User.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? "anon"
                : ctx.Connection.RemoteIpAddress?.ToString() ?? "anon");

    /// <summary>
    /// Gets or sets a value indicating whether the middleware should return HTTP 400 when
    /// an unsafe HTTP method (POST, PUT, PATCH, DELETE) is received without an idempotency
    /// key header.
    /// </summary>
    public bool RequireKeyForUnsafeMethods { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the middleware should return HTTP 400 when
    /// a safe HTTP method (GET, HEAD, OPTIONS) is received with an idempotency key header.
    /// </summary>
    public bool RejectKeyOnSafeMethods { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the middleware should tolerate idempotency
    /// key values that do not strictly conform to RFC 8941 quoted-string syntax.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool LooseHeaderParsing { get; set; } = true;

    /// <summary>
    /// Gets or sets the base URI used in RFC 7807 <c>type</c> fields for problem details
    /// responses emitted by the middleware.
    /// Defaults to <c>"https://idempotent.dev/errors/"</c>.
    /// </summary>
    public string ProblemTypeBase { get; set; } = "https://idempotent.dev/errors/";
}
