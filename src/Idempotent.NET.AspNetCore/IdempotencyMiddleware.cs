using System.Diagnostics.CodeAnalysis;
using System.Text;
using Idempotent.Fingerprinting;
using Idempotent.Internal;
using Idempotent.Parsing;
using Idempotent.ProblemDetails;
using Idempotent.Telemetry;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Idempotent;

/// <summary>
/// ASP.NET Core middleware that enforces idempotency for HTTP requests.
/// Must be registered after routing so that endpoint metadata is available.
/// </summary>
public sealed partial class IdempotencyMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IIdempotencyStore _store;
    private readonly IdempotencyOptions _opts;
    private readonly ILogger<IdempotencyMiddleware> _logger;
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes a new instance of <see cref="IdempotencyMiddleware"/>.</summary>
    public IdempotencyMiddleware(
        RequestDelegate next,
        IIdempotencyStore store,
        IOptions<IdempotencyOptions> options,
        ILogger<IdempotencyMiddleware> logger,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _next = next;
        _store = store;
        _opts = options.Value;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Processes the request through the idempotency pipeline.</summary>
    public async Task InvokeAsync(HttpContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        // ── 0. Global: reject idempotency key on safe methods ─────────────────────
        // This check applies regardless of endpoint metadata (global security policy).
        var method = ctx.Request.Method.ToUpperInvariant();
        var isSafeMethod = method is "GET" or "HEAD" or "OPTIONS";

        if (isSafeMethod && _opts.RejectKeyOnSafeMethods && ctx.Request.Headers.ContainsKey(_opts.HeaderName))
        {
            await WriteProblemAsync(ctx, 400,
                IdempotencyProblemTypes.KeyMalformed,
                "Idempotency key not allowed on safe methods",
                $"The {_opts.HeaderName} header must not be sent with {method} requests.").ConfigureAwait(false);
            return;
        }

        // ── 1. Determine if this endpoint should be processed ──────────────────────
        var (shouldProcess, endpointOverride, requireKey) = ResolveEndpointSettings(ctx);

        if (!shouldProcess)
        {
            await _next(ctx).ConfigureAwait(false);
            return;
        }

        // ── 2. Handle safe methods (pass through if no RejectKeyOnSafeMethods) ────
        if (isSafeMethod)
        {
            await _next(ctx).ConfigureAwait(false);
            return;
        }

        // ── 3. Read and parse the Idempotency-Key header ───────────────────────────
        var rawHeader = ctx.Request.Headers[_opts.HeaderName].ToString();
        var headerPresent = !string.IsNullOrEmpty(rawHeader);

        if (!headerPresent)
        {
            if (requireKey)
            {
                await WriteProblemAsync(ctx, 400,
                    IdempotencyProblemTypes.KeyRequired,
                    "Idempotency key required",
                    $"The {_opts.HeaderName} header is required for this endpoint.").ConfigureAwait(false);
                return;
            }

            // No key and not required — pass through without idempotency
            await _next(ctx).ConfigureAwait(false);
            return;
        }

        if (!IdempotencyHeaderParser.TryParse(rawHeader, _opts.LooseHeaderParsing,
                IdempotencyHeaderParser.DefaultMaxLength, out var parsedKey, out var parseError))
        {
            await WriteProblemAsync(ctx, 400,
                IdempotencyProblemTypes.KeyMalformed,
                "Idempotency key malformed",
                parseError ?? "The Idempotency-Key header value is invalid.").ConfigureAwait(false);
            return;
        }

        using var activity = IdempotencyActivity.Source.StartActivity("idempotency.check");

        // ── 4. Build scope and composite key ──────────────────────────────────────
        var scope = await _opts.ScopeProvider(ctx).ConfigureAwait(false);

        // Paths are normalized to lower case for key computation per spec §7.3
        // CA1308 suppressed: lower-case path normalization is required by spec
#pragma warning disable CA1308
        var path = ctx.Request.Path.ToString().ToLowerInvariant();
#pragma warning restore CA1308

        var idempotencyKey = new IdempotencyKey(parsedKey!, scope, method, path);
        var keyHash = idempotencyKey.ComputeStorageKey()[..16];
        activity?.SetTag(IdempotencyActivity.KeyHashTag, keyHash);

        // ── 5. Buffer request body and compute fingerprint ────────────────────────
        ctx.Request.EnableBuffering();

        ReadOnlyMemory<byte> bodyBytes;
        try
        {
            bodyBytes = await ReadBodyAsync(ctx.Request, _opts.MaxBufferedRequestBytes, ctx.RequestAborted)
                .ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            await WriteProblemAsync(ctx, 413,
                IdempotencyProblemTypes.PayloadTooLarge,
                "Request body too large",
                $"Request body exceeds the maximum of {_opts.MaxBufferedRequestBytes} bytes.").ConfigureAwait(false);
            return;
        }

        // Reset body so the handler can read it
        if (ctx.Request.Body.CanSeek)
        {
            ctx.Request.Body.Position = 0;
        }

        var excludeFields = endpointOverride?.ExcludeFromFingerprint is { Count: > 0 } ef
            ? (IList<string>)ef
            : _opts.ExcludeBodyFieldsFromFingerprint;

        var fingerprint = await FingerprintComputer.ComputeAsync(
            method,
            path,
            scope,
            ctx.Request.ContentType,
            bodyBytes,
            _opts.IncludeHeadersInFingerprint,
            ctx.Request.Headers,
            excludeFields,
            _opts.FingerprintMode,
            ctx.RequestAborted).ConfigureAwait(false);

        // ── 6. Determine TTL and conflict policy ──────────────────────────────────
        var ttl = endpointOverride?.Ttl ?? _opts.DefaultTtl;
        var conflictPolicy = endpointOverride?.ConflictPolicy ?? _opts.ConflictPolicy;

        // ── 7. Try to claim the entry ─────────────────────────────────────────────
        ClaimResult claimResult;
        try
        {
            claimResult = await _store.TryClaimAsync(
                idempotencyKey, fingerprint, _opts.LeaseDuration, ctx.RequestAborted)
                .ConfigureAwait(false);
        }
        catch (StoreUnavailableException ex)
        {
            await HandleStoreUnavailableAsync(ctx, ex).ConfigureAwait(false);
            return;
        }

        switch (claimResult.Outcome)
        {
            case ClaimOutcome.Claimed:
                await HandleClaimedAsync(ctx, idempotencyKey, ttl, activity, keyHash).ConfigureAwait(false);
                break;

            case ClaimOutcome.AlreadyInFlight:
                await HandleInFlightAsync(ctx, idempotencyKey, conflictPolicy, activity, keyHash)
                    .ConfigureAwait(false);
                break;

            case ClaimOutcome.AlreadyCompleted:
                await HandleCompletedAsync(ctx, claimResult.ExistingEntry!, idempotencyKey, fingerprint, ttl, activity, keyHash)
                    .ConfigureAwait(false);
                break;

            case ClaimOutcome.FingerprintMismatch:
                activity?.SetTag(IdempotencyActivity.OutcomeTag, IdempotencyActivity.OutcomeMismatch);
                LogOutcome(_logger, IdempotencyActivity.OutcomeMismatch, keyHash);
                await WriteProblemAsync(ctx, 422,
                    IdempotencyProblemTypes.FingerprintMismatch,
                    "Request body mismatch",
                    "The request body does not match the original request for this idempotency key.").ConfigureAwait(false);
                break;

            default:
                await _next(ctx).ConfigureAwait(false);
                break;
        }
    }

    // ── Claimed: execute handler, capture response, store ─────────────────────────

    private async Task HandleClaimedAsync(
        HttpContext ctx,
        IdempotencyKey key,
        TimeSpan ttl,
        System.Diagnostics.Activity? activity,
        string keyHash)
    {
        activity?.SetTag(IdempotencyActivity.OutcomeTag, IdempotencyActivity.OutcomeFirst);

        var originalBody = ctx.Response.Body;
        var captureStream = new ResponseCaptureStream(originalBody, _opts.MaxBufferedResponseBytes);
        ctx.Response.Body = captureStream;

        var watchdog = new LeaseWatchdog(_store, key, _opts);
        try
        {
            await _next(ctx).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
        {
            // Client disconnected — record 499 and complete
            ctx.Response.Body = originalBody;
            await captureStream.DisposeAsync().ConfigureAwait(false);
            await watchdog.DisposeAsync().ConfigureAwait(false);

            var abortResponse = new CompletedResponse
            {
                StatusCode = 499,
                Headers = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase),
                Body = [],
                ContentType = null,
                BodyTruncated = false,
            };

            try
            {
                await _store.CompleteAsync(key, abortResponse, ttl, CancellationToken.None).ConfigureAwait(false);
            }
#pragma warning disable CA1031
            catch (Exception releaseEx)
            {
                LogStoreOperationFailed(_logger, releaseEx);
            }
#pragma warning restore CA1031

            return;
        }
#pragma warning disable CA1031
        catch (Exception handlerEx)
#pragma warning restore CA1031
        {
            LogHandlerException(_logger, handlerEx);
            ctx.Response.Body = originalBody;
            await captureStream.DisposeAsync().ConfigureAwait(false);
            await watchdog.DisposeAsync().ConfigureAwait(false);

            try
            {
                await _store.ReleaseAsync(key, CancellationToken.None).ConfigureAwait(false);
            }
#pragma warning disable CA1031
            catch (Exception releaseEx)
            {
                LogStoreOperationFailed(_logger, releaseEx);
            }
#pragma warning restore CA1031

            throw;
        }

        await watchdog.DisposeAsync().ConfigureAwait(false);

        // Restore body stream
        ctx.Response.Body = originalBody;

        // Decide whether to store the response
        if (captureStream.IsOverflowed)
        {
            LogResponseOverCap(_logger, _opts.MaxBufferedResponseBytes);
            await captureStream.DisposeAsync().ConfigureAwait(false);
            return;
        }

        var capturedBytes = captureStream.GetBufferedBytes();
        await captureStream.DisposeAsync().ConfigureAwait(false);

        // Build headers snapshot (strip sensitive headers)
        var headersSnapshot = BuildHeadersSnapshot(ctx.Response);

        var completedResponse = new CompletedResponse
        {
            StatusCode = ctx.Response.StatusCode,
            Headers = headersSnapshot,
            Body = capturedBytes,
            ContentType = ctx.Response.ContentType,
            BodyTruncated = false,
        };

        try
        {
            await _store.CompleteAsync(key, completedResponse, ttl, CancellationToken.None).ConfigureAwait(false);
        }
#pragma warning disable CA1031
        catch (Exception storeEx)
        {
            LogStoreOperationFailed(_logger, storeEx);
        }
#pragma warning restore CA1031

        LogOutcome(_logger, IdempotencyActivity.OutcomeFirst, keyHash);
    }

    // ── AlreadyInFlight ────────────────────────────────────────────────────────────

    private async Task HandleInFlightAsync(
        HttpContext ctx,
        IdempotencyKey key,
        ConflictPolicy conflictPolicy,
        System.Diagnostics.Activity? activity,
        string keyHash)
    {
        if (conflictPolicy == ConflictPolicy.Wait)
        {
            // Poll until completed or timeout
            var deadline = _timeProvider.GetUtcNow() + _opts.ConflictWaitTimeout;

            while (_timeProvider.GetUtcNow() < deadline)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(50), ctx.RequestAborted).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                IdempotencyEntry? entry;
                try
                {
                    entry = await _store.GetAsync(key, ctx.RequestAborted).ConfigureAwait(false);
                }
                catch (StoreUnavailableException ex)
                {
                    await HandleStoreUnavailableAsync(ctx, ex).ConfigureAwait(false);
                    return;
                }

                if (entry?.State is IdempotencyState.CompletedSuccess or IdempotencyState.CompletedFailure)
                {
                    activity?.SetTag(IdempotencyActivity.OutcomeTag, IdempotencyActivity.OutcomeReplay);
                    activity?.SetTag(IdempotencyActivity.ReplayedTag, true);
                    LogOutcome(_logger, IdempotencyActivity.OutcomeReplay, keyHash);
                    await ReplayResponseAsync(ctx, entry).ConfigureAwait(false);
                    return;
                }
            }
        }

        // Reject (default or after timeout)
        activity?.SetTag(IdempotencyActivity.OutcomeTag, IdempotencyActivity.OutcomeConflict);
        LogOutcome(_logger, IdempotencyActivity.OutcomeConflict, keyHash);
        await WriteProblemAsync(ctx, 409,
            IdempotencyProblemTypes.ConflictInFlight,
            "Request already in progress",
            "A request with this idempotency key is already being processed. Try again later.").ConfigureAwait(false);
    }

    // ── AlreadyCompleted ───────────────────────────────────────────────────────────

    private async Task HandleCompletedAsync(
        HttpContext ctx,
        IdempotencyEntry existingEntry,
        IdempotencyKey key,
        RequestFingerprint fingerprint,
        TimeSpan ttl,
        System.Diagnostics.Activity? activity,
        string keyHash)
    {
        // Check FailureReplayPolicy — if RetryFailure and it was a failure, re-execute
        if (_opts.FailureReplayPolicy == FailureReplayPolicy.RetryFailure &&
            existingEntry.State == IdempotencyState.CompletedFailure)
        {
            ClaimResult reClaimResult;
            try
            {
                reClaimResult = await _store.TryClaimAsync(
                    key, fingerprint, _opts.LeaseDuration, ctx.RequestAborted).ConfigureAwait(false);
            }
            catch (StoreUnavailableException ex)
            {
                await HandleStoreUnavailableAsync(ctx, ex).ConfigureAwait(false);
                return;
            }

            if (reClaimResult.Outcome == ClaimOutcome.Claimed)
            {
                await HandleClaimedAsync(ctx, key, ttl, activity, keyHash).ConfigureAwait(false);
                return;
            }
        }

        // Replay the stored response
        activity?.SetTag(IdempotencyActivity.OutcomeTag, IdempotencyActivity.OutcomeReplay);
        activity?.SetTag(IdempotencyActivity.ReplayedTag, true);
        LogOutcome(_logger, IdempotencyActivity.OutcomeReplay, keyHash);
        await ReplayResponseAsync(ctx, existingEntry).ConfigureAwait(false);
    }

    // ── Response replay ───────────────────────────────────────────────────────────

    private async Task ReplayResponseAsync(HttpContext ctx, IdempotencyEntry entry)
    {
        var response = entry.Response;
        if (response is null)
        {
            ctx.Response.StatusCode = 204;
            return;
        }

        ctx.Response.StatusCode = response.StatusCode;

        // Write headers, skipping sensitive ones and those to be regenerated
        foreach (var (name, values) in response.Headers)
        {
            if (_opts.SensitiveResponseHeaders.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (_opts.RegenerateOnReplay.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var val in values)
            {
                ctx.Response.Headers.Append(name, val);
            }
        }

        // Regenerate Date header
        if (_opts.RegenerateOnReplay.Contains("Date", StringComparer.OrdinalIgnoreCase))
        {
            ctx.Response.Headers["Date"] = _timeProvider.GetUtcNow().ToString("R");
        }

        // Add idempotency replay headers
        ctx.Response.Headers["Idempotency-Replayed"] = "true";
        ctx.Response.Headers["Idempotency-Original-Date"] = entry.CreatedAt.ToString("R");

        // Write body
        if (response.Body.Length > 0 && !response.BodyTruncated)
        {
            if (!string.IsNullOrEmpty(response.ContentType))
            {
                ctx.Response.ContentType = response.ContentType;
            }

            await ctx.Response.Body.WriteAsync(response.Body, ctx.RequestAborted).ConfigureAwait(false);
        }
    }

    // ── Store unavailable ─────────────────────────────────────────────────────────

    private async Task HandleStoreUnavailableAsync(HttpContext ctx, StoreUnavailableException ex)
    {
        LogStoreUnavailable(_logger, _opts.StoreFailurePolicy.ToString());

        if (_opts.StoreFailurePolicy == StoreFailurePolicy.FailOpen)
        {
            // Pass the request through without idempotency enforcement
            await _next(ctx).ConfigureAwait(false);
            return;
        }

        // FailClosed — return 503
        await WriteProblemAsync(ctx, 503,
            IdempotencyProblemTypes.StoreUnavailable,
            "Idempotency store unavailable",
            "The idempotency service is temporarily unavailable. Please retry your request.").ConfigureAwait(false);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────────

    private (bool shouldProcess, IdempotencyEndpointOverride? endpointOverride, bool requireKey) ResolveEndpointSettings(
        HttpContext ctx)
    {
        var endpoint = ctx.GetEndpoint();

        // Check for IdempotencyEndpointMetadata (from .RequireIdempotency())
        if (endpoint?.Metadata.GetMetadata<IdempotencyEndpointMetadata>() is { } meta)
        {
            return (true, meta.Override, meta.Override.RequireKey);
        }

        // Check for [Idempotent] attribute
        if (endpoint?.Metadata.GetMetadata<IIdempotencyEndpointMetadata>() is IdempotentAttribute attr)
        {
            var overrideFromAttr = new IdempotencyEndpointOverride
            {
                Ttl = attr.TtlHours > 0 ? TimeSpan.FromHours(attr.TtlHours) : null,
                RequireKey = attr.RequireKey,
            };
            return (true, overrideFromAttr, attr.RequireKey);
        }

        // Fall back to global RequireKeyForUnsafeMethods
        if (_opts.RequireKeyForUnsafeMethods)
        {
            var method = ctx.Request.Method.ToUpperInvariant();
            var isUnsafe = method is "POST" or "PUT" or "PATCH" or "DELETE";
            if (isUnsafe)
            {
                return (true, null, true);
            }
        }

        return (false, null, false);
    }

    private Dictionary<string, string[]> BuildHeadersSnapshot(HttpResponse response)
    {
        var dict = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        foreach (var header in response.Headers)
        {
            if (_opts.SensitiveResponseHeaders.Contains(header.Key, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            dict[header.Key] = header.Value.ToArray()!;
        }

        return dict;
    }

    private static async Task<ReadOnlyMemory<byte>> ReadBodyAsync(
        HttpRequest request, long maxBytes, CancellationToken ct)
    {
        if (!request.Body.CanRead)
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        int read;

        while ((read = await request.Body.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            if (ms.Length + read > maxBytes)
            {
                throw new InvalidOperationException("Request body exceeds maximum allowed size.");
            }

            await ms.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
        }

        return ms.ToArray();
    }

    [SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
        Justification = "Problem details are simple anonymous types with known structure; serialized manually.")]
    [SuppressMessage("AOT", "IL3050:RequiresDynamicCode",
        Justification = "Problem details are simple anonymous types with known structure; serialized manually.")]
    private async Task WriteProblemAsync(HttpContext ctx, int status, string type, string title, string detail)
    {
        if (ctx.Response.HasStarted)
        {
            return;
        }

        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/problem+json";

        // Write manually to avoid IL2026/IL3050 with anonymous types
        var json = BuildProblemJson(_opts.ProblemTypeBase + type, title, status, detail);
        var bytes = Encoding.UTF8.GetBytes(json);
        await ctx.Response.Body.WriteAsync(bytes, ctx.RequestAborted).ConfigureAwait(false);
    }

    private static string BuildProblemJson(string type, string title, int status, string detail)
    {
        // Simple manual JSON build to avoid reflection-based serialization
        var sb = new StringBuilder();
        sb.Append('{');
        sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"\"type\":{EscapeJson(type)},");
        sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"\"title\":{EscapeJson(title)},");
        sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"\"status\":{status},");
        sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"\"detail\":{EscapeJson(detail)}");
        sb.Append('}');
        return sb.ToString();
    }

    private static string EscapeJson(string value)
    {
        var escaped = value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }

    // ── Structured logging ────────────────────────────────────────────────────────

    [LoggerMessage(1000, LogLevel.Information, "Idempotency: {Outcome} for key hash {KeyHash}")]
    private static partial void LogOutcome(ILogger logger, string outcome, string keyHash);

    [LoggerMessage(1001, LogLevel.Warning, "Idempotency store unavailable, applying {Policy} policy")]
    private static partial void LogStoreUnavailable(ILogger logger, string policy);

    [LoggerMessage(1002, LogLevel.Warning, "Response body exceeds cap ({Cap} bytes), skipping cache")]
    private static partial void LogResponseOverCap(ILogger logger, long cap);

    [LoggerMessage(1003, LogLevel.Warning, "Handler threw unhandled exception; releasing idempotency claim")]
    private static partial void LogHandlerException(ILogger logger, Exception ex);

    [LoggerMessage(1004, LogLevel.Warning, "Store operation failed during cleanup")]
    private static partial void LogStoreOperationFailed(ILogger logger, Exception ex);
}
