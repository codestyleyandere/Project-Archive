using ArduionoGamepad.Core.Hid;
using ArduionoGamepad.Core.Serial;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Проверки сбоев и отмены на тестовых потоках в памяти.</summary>
public sealed class SerialTransportTests
{
    // Создаёт контрольное сообщение с заданным номером.
    private static byte[] Message(ushort seq) => HidProtocol.Encode(PacketType.Heartbeat, seq);
    // Открывает искусственный канал для проверки.
    private static Task Open(ISerialTransport channel) =>
        channel.OpenAsync(SerialTransport.LoopbackPort, 115200, default);

    /// <summary>Чтение не теряет части сообщения при поступлении фрагментами.</summary>
    [Fact]
    public async Task ExactReadsSupportFragmentationAndAnOutstandingRead()
    {
        await using var transport = new HidChannel();
        await Open(transport);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var pending = transport.ReadFrameAsync(limit.Token);
        Assert.False(pending.IsCompleted);
        var frame = HidProtocol.Encode(PacketType.MotionSample, 16, new byte[8]);
        await transport.WriteAsync(frame, limit.Token);
        await transport.WriteAsync(Message(17), limit.Token);
        Assert.Equal(frame, await pending);
        Assert.Equal(Message(17), await transport.ReadFrameAsync(limit.Token));
    }

    /// <summary>После конца потока новая операция восстанавливает соединение.</summary>
    [Fact]
    public async Task EndOfStreamReconnectsOnNextOperation()
    {
        int opens = 0;
        await using var transport = new HidChannel(() =>
            ++opens == 1 ? new MemoryStream(Message(3)[..8]) : new LoopbackStream());
        await Open(transport);
        await Assert.ThrowsAsync<EndOfStreamException>(() => transport.ReadFrameAsync(default));
        Assert.False(transport.IsOpen);
        await transport.WriteAsync(Message(4), default);
        Assert.True(transport.IsOpen);
        Assert.Equal(Message(4), await transport.ReadFrameAsync(default));
        Assert.Equal(2, opens);
    }

    /// <summary>Неоднозначный исход записи исключает повтор отправки.</summary>
    [Fact]
    public async Task FailedWriteIsNeverSentTwice()
    {
        int opens = 0;
        var broken = new FailAfterWrite();
        await using var transport = new HidChannel(() => ++opens == 1 ? broken : new LoopbackStream());
        await Open(transport);
        await Assert.ThrowsAsync<IOException>(() => transport.WriteAsync(Message(5), default));
        Assert.Equal(Message(5), broken.ToArray());
        Assert.Equal(1, opens);
        await transport.WriteAsync(Message(6), default);
        Assert.Equal(Message(6), await transport.ReadFrameAsync(default));
        Assert.Equal(2, opens);
    }

    /// <summary>Повреждённый фрагмент закрывает соединение.</summary>
    [Fact]
    public async Task CorruptFrameInvalidatesTheConnection()
    {
        byte[] bad = Message(7);
        bad[^1] ^= 1;
        await using var transport = new HidChannel(() => new MemoryStream(bad));
        await Open(transport);
        await Assert.ThrowsAsync<InvalidDataException>(() => transport.ReadFrameAsync(default));
        Assert.False(transport.IsOpen);
    }

    /// <summary>Отмена и освобождение ресурса прекращают ожидание чтения.</summary>
    [Fact]
    public async Task CancellationAndDisposalReleaseBlockedReaders()
    {
        await using var transport = new HidChannel();
        await Open(transport);
        using var source = new CancellationTokenSource();
        var pending = transport.ReadFrameAsync(source.Token);
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.False(transport.IsOpen);
        var afterReconnect = transport.ReadFrameAsync(default);
        await transport.DisposeAsync();
        await Assert.ThrowsAsync<EndOfStreamException>(() => afterReconnect.WaitAsync(TimeSpan.FromSeconds(5)));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.WriteAsync(Message(8), default));
    }

    /// <summary>Недопустимые данные, закрытый канал и физический адрес отклоняются.</summary>
    [Fact]
    public async Task RejectsUnopenedChannelInvalidFrameAndPhysicalEndpoint()
    {
        await using var transport = new HidChannel();
        await Assert.ThrowsAsync<InvalidOperationException>(() => transport.ReadFrameAsync(default));
        await Assert.ThrowsAsync<NotSupportedException>(() => transport.OpenAsync("COM1", 115200, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            transport.OpenAsync(SerialTransport.LoopbackPort, 0, default));
        await Open(transport);
        await Open(transport);
        await Assert.ThrowsAsync<InvalidDataException>(() => transport.WriteAsync(new byte[100], default));
        Assert.True(transport.IsOpen);
    }

    /// <summary>Поток с ошибкой сразу после принятия данных.</summary>
    private sealed class FailAfterWrite : MemoryStream
    {
        /// <summary>Имитирует разрыв после успешной записи в память.</summary>
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
        {
            await base.WriteAsync(buffer, ct);
            throw new IOException("Имитация разрыва связи после записи.");
        }
    }
}
