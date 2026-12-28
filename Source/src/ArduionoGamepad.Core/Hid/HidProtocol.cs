using System.Buffers.Binary;
using System.Collections.Immutable;

namespace ArduionoGamepad.Core.Hid;

/// <summary>Типы диагностических сообщений стенда. Порядок и значения сверяются с контрольными примерами.</summary>
public enum PacketType : byte
{
    Heartbeat = 1,
    PressSample = 2,
    MotionSample = 3,
    ReleaseAll = 4,
    Acknowledgement = 5
}

/// <summary>Декодированный кадр. Содержимое доступно только для чтения.</summary>
public sealed record Frame(PacketType Type, ushort Sequence, ImmutableArray<byte> Payload);

/// <summary>Потокобезопасная нумерация тестовых сообщений.</summary>
public sealed class SequenceCounter(ushort first = 0)
{
    private int _last = first - 1;
    /// <summary>Возвращает очередной номер, переходя к нулю после максимального значения.</summary>
    public ushort Next() => unchecked((ushort)Interlocked.Increment(ref _last));
}

/// <summary>Локальные записи для проверки протокола. Эти байты используются только на стенде.</summary>
public static class HidProtocol
{
    /// <summary>Размер постоянной части перед содержимым кадра в байтах.</summary>
    public const int HeaderSize = 7;
    /// <summary>Место под контрольную сумму в конце диагностического сообщения.</summary>
    public const int ChecksumSize = 2;
    /// <summary>Наибольшая допустимая длина одного сообщения с заголовком и контрольной суммой.</summary>
    public const int MaxFrameSize = HeaderSize + 8 + ChecksumSize;
    private const byte Version = 1;

    // Связываем вид сообщения и его допустимую длину. Незнакомые варианты отклоняем.
    private static int PayloadSize(PacketType type) => type switch
    {
        PacketType.Heartbeat or PacketType.ReleaseAll or PacketType.Acknowledgement => 0,
        PacketType.PressSample => 4,
        PacketType.MotionSample => 8,
        _ => throw new InvalidDataException("Неизвестный тип кадра.")
    };

    /// <summary>Проверяет соответствие типа и размера перед созданием массива кадра.</summary>
    public static byte[] Encode(PacketType type, ushort sequence, ReadOnlySpan<byte> payload = default)
    {
        if (payload.Length != PayloadSize(type))
            throw new ArgumentException("Размер данных не совпадает с типом кадра.", nameof(payload));
        byte[] result = new byte[HeaderSize + payload.Length + ChecksumSize];
        "SR"u8.CopyTo(result);
        result[2] = Version;
        result[3] = (byte)type;
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(4), sequence);
        result[6] = (byte)payload.Length;
        payload.CopyTo(result.AsSpan(HeaderSize));
        ushort crc = Crc16.Compute(result.AsSpan(0, result.Length - ChecksumSize));
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(result.Length - ChecksumSize), crc);
        return result;
    }

    /// <summary>По проверенному заголовку определяет ожидаемую полную длину сообщения.</summary>
    public static int GetFrameLength(ReadOnlySpan<byte> header)
    {
        if (header.Length < HeaderSize || !header[..2].SequenceEqual("SR"u8) || header[2] != Version)
            throw new InvalidDataException("Неверный заголовок кадра.");
        int size = PayloadSize((PacketType)header[3]);
        if (header[6] != size)
            throw new InvalidDataException("Размер данных не совпадает с типом кадра.");
        return HeaderSize + size + ChecksumSize;
    }

    /// <summary>Принимает ровно один полный диагностический кадр и проверяет его целостность.</summary>
    public static Frame Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != GetFrameLength(bytes))
            throw new InvalidDataException("Ожидался один целый кадр.");
        if (BinaryPrimitives.ReadUInt16LittleEndian(bytes[^ChecksumSize..]) != Crc16.Compute(bytes[..^ChecksumSize]))
            throw new InvalidDataException("Контрольная сумма кадра не совпала.");
        return new Frame((PacketType)bytes[3], BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]),
            ImmutableArray.Create(bytes[HeaderSize..^ChecksumSize]));
    }
}
