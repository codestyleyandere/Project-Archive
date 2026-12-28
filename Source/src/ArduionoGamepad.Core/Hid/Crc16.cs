namespace ArduionoGamepad.Core.Hid;

/// <summary>CRC-16/CCITT-FALSE помогает обнаруживать случайные ошибки передачи.</summary>
public static class Crc16
{
    /// <summary>Вычисляет контрольную сумму переданных байтов для обнаружения ошибки передачи в тестовом кадре.</summary>
    public static ushort Compute(ReadOnlySpan<byte> data)
    {
        ushort crc = ushort.MaxValue;
        foreach (byte b in data)
        {
            crc ^= (ushort)(b << 8);
            for (int bit = 0; bit < 8; bit++)
                crc = unchecked((ushort)((crc << 1) ^ ((crc & 0x8000) == 0 ? 0 : 0x1021)));
        }
        return crc;
    }
}
