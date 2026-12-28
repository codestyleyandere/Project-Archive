using System.Threading.Channels;

namespace ArduionoGamepad.Core.Serial;

/// <summary>Ограниченный поток для стенда. Блоки намеренно обрываются посреди кадра.</summary>
internal sealed class LoopbackStream : Stream
{
    private readonly Channel<byte[]> _channel = Channel.CreateBounded<byte[]>(64);
    private ReadOnlyMemory<byte> _pending;

    /// <summary>Возвращает доступную часть записи. Хвост остаётся до следующего чтения.</summary>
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

    /// <summary>Кладёт копию данных в локальную очередь с поддержкой отмены.</summary>
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        if (buffer.IsEmpty)
            return;
        try { await _channel.Writer.WriteAsync(buffer.ToArray(), ct).ConfigureAwait(false); }
        catch (ChannelClosedException error) { throw new IOException("Канал закрыт.", error); }
    }

    /// <summary>Закрывает внутренний канал, чтобы ожидающие операции могли завершиться.</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _channel.Writer.TryComplete();
        base.Dispose(disposing);
    }

    /// <summary>Канал поддерживает асинхронное чтение.</summary>
    public override bool CanRead => true;
    /// <summary>Канал поддерживает асинхронную запись.</summary>
    public override bool CanWrite => true;
    /// <summary>Очередь потребляется по порядку без перемотки.</summary>
    public override bool CanSeek => false;
    /// <summary>У незавершённого потока событий нет фиксированной длины.</summary>
    public override long Length => throw new NotSupportedException();
    /// <summary>Произвольная позиция для очереди не определена.</summary>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }
    /// <summary>Запись сразу попадает в очередь и не требует отдельного сброса.</summary>
    public override void Flush() { }
    /// <summary>Синхронный вариант не поддерживается, используйте асинхронный контракт стенда.</summary>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    /// <summary>Синхронная запись недоступна, чтобы сохранялась поддержка отмены.</summary>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    /// <summary>Позиционирование внутри очереди не поддерживается.</summary>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    /// <summary>Канал не допускает произвольного изменения длины.</summary>
    public override void SetLength(long value) => throw new NotSupportedException();
}
