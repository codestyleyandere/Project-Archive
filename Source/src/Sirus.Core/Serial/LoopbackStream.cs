using System.Threading.Channels;

namespace Sirus.Core.Serial;

/// <summary>Bounded local byte stream. Chunks deliberately split frame boundaries.</summary>
internal sealed class LoopbackStream : Stream
{
    private readonly Channel<byte[]> _channel = Channel.CreateBounded<byte[]>(64);
    private ReadOnlyMemory<byte> _pending;

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        if (buffer.IsEmpty)
            return 0;
        if (_pending.IsEmpty)
        {
            try { _pending = await _channel.Reader.ReadAsync(ct).ConfigureAwait(false); }
            catch (ChannelClosedException) { return 0; }
        }
        int count = Math.Min(3, Math.Min(buffer.Length, _pending.Length));
        _pending[..count].CopyTo(buffer);
        _pending = _pending[count..];
        return count;
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        if (buffer.IsEmpty)
            return;
        try { await _channel.Writer.WriteAsync(buffer.ToArray(), ct).ConfigureAwait(false); }
        catch (ChannelClosedException error) { throw new IOException("Канал закрыт.", error); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _channel.Writer.TryComplete();
        base.Dispose(disposing);
    }

    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
