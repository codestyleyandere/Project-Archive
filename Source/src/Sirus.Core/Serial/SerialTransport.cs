namespace Sirus.Core.Serial;

/// <summary>Stage A serial framing and reconnect logic over an isolated loopback endpoint.</summary>
public abstract class SerialTransport : ISerialTransport, IAsyncDisposable
{
    public const string LoopbackPort = "loop://sirus";
    private readonly Func<Stream> _connect;
    private readonly SemaphoreSlim _read = new(1, 1), _write = new(1, 1);
    private readonly object _gate = new();
    private Stream? _stream;
    private bool _configured, _disposed;
    private int _baud;

    private protected SerialTransport() : this(() => new LoopbackStream()) { }
    private protected SerialTransport(Func<Stream> connect) => _connect = connect;

    private protected abstract int HeaderSize { get; }
    private protected abstract int MaxFrameSize { get; }
    private protected abstract int FrameLength(ReadOnlySpan<byte> header);
    private protected abstract void Validate(ReadOnlySpan<byte> frame);

    public bool IsOpen
    {
        get { lock (_gate) return _stream is not null; }
    }

    public Task OpenAsync(string port, int baud, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(baud);
        if (port != LoopbackPort)
            throw new NotSupportedException($"Локальный стенд поддерживает только {LoopbackPort}.");
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_stream is not null && baud != _baud)
                throw new InvalidOperationException("Нельзя менять скорость открытого канала.");
            _stream ??= _connect();
            _configured = true;
            _baud = baud;
        }
        return Task.CompletedTask;
    }

    private Stream Connected()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_configured)
                throw new InvalidOperationException("Сначала откройте канал.");
            return _stream ??= _connect();
        }
    }

    private void Invalidate(Stream stream)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_stream, stream))
                return;
            _stream = null;
        }
        stream.Dispose();
    }

    public async Task WriteAsync(ReadOnlyMemory<byte> frame, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (frame.Length > MaxFrameSize)
            throw new InvalidDataException("Слишком длинный кадр.");
        byte[] copy = frame.ToArray();
        Validate(copy);
        await _write.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Stream stream = Connected();
            try
            {
                await stream.WriteAsync(copy, ct).ConfigureAwait(false);
                await stream.FlushAsync(ct).ConfigureAwait(false);
            }
            catch
            {
                // The peer may have seen a partial or complete record. Never replay it.
                Invalidate(stream);
                throw;
            }
        }
        finally { _write.Release(); }
    }

    public async Task<byte[]> ReadFrameAsync(CancellationToken ct)
    {
        await _read.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Stream stream = Connected();
            try
            {
                byte[] header = new byte[HeaderSize];
                await stream.ReadExactlyAsync(header, ct).ConfigureAwait(false);
                int length = FrameLength(header);
                if (length < header.Length || length > MaxFrameSize)
                    throw new InvalidDataException("Размер кадра за пределами допустимого диапазона.");
                byte[] frame = new byte[length];
                header.CopyTo(frame, 0);
                await stream.ReadExactlyAsync(frame.AsMemory(header.Length), ct).ConfigureAwait(false);
                Validate(frame);
                return frame;
            }
            catch
            {
                Invalidate(stream);
                throw;
            }
        }
        finally { _read.Release(); }
    }

    public ValueTask DisposeAsync()
    {
        Stream? stream;
        lock (_gate)
        {
            _disposed = true;
            stream = _stream;
            _stream = null;
        }
        return stream?.DisposeAsync() ?? ValueTask.CompletedTask;
    }
}
