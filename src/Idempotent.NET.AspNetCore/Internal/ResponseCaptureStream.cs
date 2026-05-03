namespace Idempotent.Internal;

/// <summary>
/// Wraps the original response body stream, tee-ing all writes into an in-memory buffer
/// up to a configurable cap.  Once the cap is reached <see cref="IsOverflowed"/> is set
/// and subsequent writes are still forwarded to the inner stream but no longer buffered.
/// </summary>
internal sealed class ResponseCaptureStream : Stream
{
    private readonly Stream _inner;
    private readonly MemoryStream _buffer = new();
    private readonly long _cap;
    private bool _overflowed;

    public ResponseCaptureStream(Stream inner, long cap)
    {
        _inner = inner;
        _cap = cap;
    }

    /// <summary>Returns <see langword="true"/> when buffered bytes exceed <c>cap</c>.</summary>
    public bool IsOverflowed => _overflowed;

    /// <summary>Returns all bytes captured so far (empty when overflowed).</summary>
    public byte[] GetBufferedBytes() => _buffer.ToArray();

    // ── Stream write path ──────────────────────────────────────────────────────────

    public override void Write(byte[] buffer, int offset, int count)
    {
        _inner.Write(buffer, offset, count);
        CaptureBytes(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        _inner.Write(buffer);
        CaptureSpan(buffer);
    }

    public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        await _inner.WriteAsync(buffer.AsMemory(offset, count), cancellationToken).ConfigureAwait(false);
        CaptureBytes(buffer, offset, count);
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await _inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        CaptureSpan(buffer.Span);
    }

    public override void WriteByte(byte value)
    {
        _inner.WriteByte(value);
        if (!_overflowed)
        {
            if (_buffer.Length + 1 > _cap)
            {
                _overflowed = true;
            }
            else
            {
                _buffer.WriteByte(value);
            }
        }
    }

    public override void Flush() => _inner.Flush();

    public override Task FlushAsync(CancellationToken cancellationToken)
        => _inner.FlushAsync(cancellationToken);

    // ── Stream read path (delegate to inner) ───────────────────────────────────────

    public override bool CanRead => _inner.CanRead;
    public override bool CanSeek => _inner.CanSeek;
    public override bool CanWrite => _inner.CanWrite;
    public override long Length => _inner.Length;

    public override long Position
    {
        get => _inner.Position;
        set => _inner.Position = value;
    }

    public override int Read(byte[] buffer, int offset, int count)
        => _inner.Read(buffer, offset, count);

    public override long Seek(long offset, SeekOrigin origin)
        => _inner.Seek(offset, origin);

    public override void SetLength(long value)
        => _inner.SetLength(value);

    // ── Dispose ────────────────────────────────────────────────────────────────────

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _buffer.Dispose();
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    // ── Helpers ────────────────────────────────────────────────────────────────────

    private void CaptureBytes(byte[] buffer, int offset, int count)
    {
        if (_overflowed)
        {
            return;
        }

        if (_buffer.Length + count > _cap)
        {
            _overflowed = true;
        }
        else
        {
            _buffer.Write(buffer, offset, count);
        }
    }

    private void CaptureSpan(ReadOnlySpan<byte> span)
    {
        if (_overflowed)
        {
            return;
        }

        if (_buffer.Length + span.Length > _cap)
        {
            _overflowed = true;
        }
        else
        {
            _buffer.Write(span);
        }
    }
}
