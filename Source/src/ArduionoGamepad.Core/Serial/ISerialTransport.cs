namespace ArduionoGamepad.Core.Serial;

// Контракт обмена кадрами на стенде. В проекте доступен изолированный виртуальный канал.

/// <summary>Контракт асинхронного обмена целыми кадрами для локального стенда.</summary>
public interface ISerialTransport
{
    /// <summary>Состояние текущего соединения с потоком.</summary>
    bool IsOpen { get; }
    /// <summary>Проверяет параметры открытия и учитывает уже отменённый запрос.</summary>
    Task OpenAsync(string port, int baud, CancellationToken ct);
    /// <summary>Передаёт один кадр без смешивания с параллельной записью.</summary>
    Task WriteAsync(ReadOnlyMemory<byte> frame, CancellationToken ct);
    /// <summary>Возвращает одно полное проверенное сообщение либо ошибку чтения.</summary>
    Task<byte[]> ReadFrameAsync(CancellationToken ct);
}
