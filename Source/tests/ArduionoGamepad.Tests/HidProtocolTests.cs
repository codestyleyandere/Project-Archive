using ArduionoGamepad.Core.Hid;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Проверки формата локальных контрольных сообщений.</summary>
public sealed class HidProtocolTests
{
    /// <summary>Сверяет известный пример и сообщение без данных.</summary>
    [Fact]
    public void ChecksReferenceVectorAndEmptyMessage()
    {
        Assert.Equal((ushort)0x29B1, Crc16.Compute("123456789"u8));
        Assert.Equal((ushort)0xFFFF, Crc16.Compute([]));
    }

    /// <summary>Проверяет полноту записи и независимость её содержимого от исходного массива.</summary>
    [Theory]
    [InlineData(PacketType.Heartbeat, 0)]
    [InlineData(PacketType.PressSample, 4)]
    [InlineData(PacketType.MotionSample, 8)]
    [InlineData(PacketType.ReleaseAll, 0)]
    [InlineData(PacketType.Acknowledgement, 0)]
    public void EncodesOneWholeRecordAndCopiesItsPayload(PacketType type, int length)
    {
        byte[] payload = Enumerable.Range(1, length).Select(i => (byte)i).ToArray();
        var encoded = HidProtocol.Encode(type, 0x1234, payload);
        Assert.Equal((byte)0x34, encoded[4]);
        Assert.Equal((byte)0x12, encoded[5]);
        Assert.Equal(encoded.Length, HidProtocol.GetFrameLength(encoded[..HidProtocol.HeaderSize]));
        var decoded = HidProtocol.Decode(encoded);
        Array.Clear(encoded);
        Assert.Equal(type, decoded.Type);
        Assert.Equal(0x1234, decoded.Sequence);
        Assert.Equal(payload, decoded.Payload.ToArray());
    }

    /// <summary>Усечение, лишние байты и одиночная ошибка делают образец недопустимым.</summary>
    [Fact]
    public void RejectsTruncationTrailingBytesAndAllSingleBitErrors()
    {
        byte[] encoded = HidProtocol.Encode(PacketType.MotionSample, 1, new byte[8]);
        for (int i = 0; i < encoded.Length; i++)
        {
            Assert.Throws<InvalidDataException>(() => HidProtocol.Decode(encoded[..i]));
            for (int bit = 0; bit < 8; bit++)
            {
                byte[] damaged = encoded.ToArray();
                damaged[i] ^= (byte)(1 << bit);
                Assert.Throws<InvalidDataException>(() => HidProtocol.Decode(damaged));
            }
        }
        Assert.Throws<InvalidDataException>(() => HidProtocol.Decode([.. encoded, 0]));
        Assert.Throws<ArgumentException>(() => HidProtocol.Encode(PacketType.Heartbeat, 0, [1]));
        Assert.Throws<InvalidDataException>(() => HidProtocol.Encode((PacketType)255, 0));
    }

    /// <summary>Счётчик повторяет цикл и согласован между потоками.</summary>
    [Fact]
    public void SequenceWrapsAndIsThreadSafe()
    {
        var rollover = new SequenceCounter(ushort.MaxValue);
        Assert.Equal(ushort.MaxValue, rollover.Next());
        Assert.Equal(0, rollover.Next());
        var counter = new SequenceCounter();
        var values = new ushort[1000];
        Parallel.For(0, values.Length, i => values[i] = counter.Next());
        Assert.Equal(values.Length, values.Distinct().Count());
    }
}
