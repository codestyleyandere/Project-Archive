using System.Buffers.Binary;
using ArduionoGamepad.Core.Hid;
using ArduionoGamepad.Core.Model;

namespace ArduionoGamepad.Core.Input;

/// <summary>Кодирует тестовые события только для виртуального канала внутри процесса.</summary>
public sealed class HidSerialSink(HidChannel transport) : IInputSink
{
    private readonly SequenceCounter _counter = new();
    private readonly SemaphoreSlim _order = new(1, 1);

    /// <summary>Подготавливает диагностический образец длительности с предварительной проверкой параметров.</summary>
    public Task PressAsync(HidKey key, int holdMs, CancellationToken ct)
    {
        InputChecks.Press(key, holdMs);
        var sample = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(sample, key.Id);
        BinaryPrimitives.WriteUInt16LittleEndian(sample.AsSpan(2), (ushort)holdMs);
        return SendAsync(PacketType.PressSample, sample, ct);
    }

    /// <summary>Передаёт учебный пример смещения в локальный канал.</summary>
    public Task MoveMouseAsync(int dx, int dy, CancellationToken ct)
    {
        var sample = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(sample, dx);
        BinaryPrimitives.WriteInt32LittleEndian(sample.AsSpan(4), dy);
        return SendAsync(PacketType.MotionSample, sample, ct);
    }

    /// <summary>Фиксирует завершение серии тестовых состояний.</summary>
    public Task ReleaseAllAsync(CancellationToken ct) => SendAsync(PacketType.ReleaseAll, [], ct);

    // Отправки упорядочены, чтобы параллельные проверки не смешивали номера сообщений.
    private async Task SendAsync(PacketType type, byte[] payload, CancellationToken ct)
    {
        await _order.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var frame = HidProtocol.Encode(type, _counter.Next(), payload);
            await transport.WriteAsync(frame, ct).ConfigureAwait(false);
        }
        finally { _order.Release(); }
    }
}
