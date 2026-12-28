namespace ArduionoGamepad.Core.Serial;

/// <summary>Проверяет разбор кадров и повторное открытие изолированного виртуального канала.</summary>
public abstract class SerialTransport : ISerialTransport, IAsyncDisposable
{
    /// <summary>Единственное имя, поддерживаемое локальным стендом. Физическое устройство не открывается.</summary>
    public const string LoopbackPort = "loop://arduionogamepad";
    private readonly Func<Stream> _connect;
    private readonly SemaphoreSlim _read = new(1, 1), _write = new(1, 1);
    private readonly object _gate = new();
    private Stream? _stream;
    private bool _configured, _disposed;
    private int _baud;

    /// <summary>По умолчанию используется очередь байтов в памяти.</summary>
    private protected SerialTransport() : this(() => new LoopbackStream()) { }
    /// <summary>Тестовая фабрика позволяет воспроизводить частичное чтение и сбои потока.</summary>
    private protected SerialTransport(Func<Stream> connect) => _connect = connect;

    /// <summary>Минимальный объём данных для распознавания кадра.</summary>
    private protected abstract int HeaderSize { get; }
    /// <summary>Верхняя граница размера до выделения буфера.</summary>
    private protected abstract int MaxFrameSize { get; }
    /// <summary>Подкласс проверяет заголовок и сообщает полную длину.</summary>
    private protected abstract int FrameLength(ReadOnlySpan<byte> header);
    /// <summary>Общая точка проверки завершённого кадра конкретным протоколом.</summary>
    private protected abstract void Validate(ReadOnlySpan<byte> frame);

    /// <summary>Показывает, есть ли открытый поток после последней операции.</summary>
    public bool IsOpen
    {
        get { lock (_gate) return _stream is not null; }
    }

    /// <summary>Проверяет параметры имитации соединения и запрещает незаметную смену настроек открытого канала.</summary>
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

    // После обрыва используем новый поток только для уже настроенного стенда.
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

    // Отбрасываем именно ошибочный поток, не закрывая более новый экземпляр.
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

    /// <summary>Проверяет и последовательно передаёт сообщения. Сбой не оставляет повреждённый поток активным.</summary>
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
                // Часть кадра или весь кадр уже могли дойти. Не повторяем отправку.
                Invalidate(stream);
                throw;
            }
        }
        finally { _write.Release(); }
    }

    /// <summary>Дочитывает заголовок и содержимое до границы кадра и проверяет результат.</summary>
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

    /// <summary>Завершает канал и не позволяет заново использовать освобождённый объект.</summary>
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
