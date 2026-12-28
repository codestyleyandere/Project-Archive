using ArduionoGamepad.Core.Serial;

namespace ArduionoGamepad.Core.Hid;

/// <summary>Преобразует сообщения стенда в кадры. Транспорт работает с готовыми байтами.</summary>
public sealed class HidChannel : SerialTransport
{
    /// <summary>Создаёт локальный диагностический канал без аппаратного подключения.</summary>
    public HidChannel() { }
    // Тесты подставляют поток с управляемой ошибкой или задержкой.
    internal HidChannel(Func<Stream> connect) : base(connect) { }

    /// <summary>Сколько начальных байтов нужно для проверки объявления длины.</summary>
    private protected override int HeaderSize => HidProtocol.HeaderSize;
    /// <summary>Верхняя граница буфера задаётся форматом протокола.</summary>
    private protected override int MaxFrameSize => HidProtocol.MaxFrameSize;
    /// <summary>Поручает проверку заголовка единому описанию формата.</summary>
    private protected override int FrameLength(ReadOnlySpan<byte> header) => HidProtocol.GetFrameLength(header);
    /// <summary>Отбрасывает неполный кадр и повреждённые данные до выдачи результата.</summary>
    private protected override void Validate(ReadOnlySpan<byte> frame) => HidProtocol.Decode(frame);
}
