using System.Globalization;

namespace Sirus.Core.Patterns;

/// <summary>A byte pattern where ?? consumes exactly one byte.</summary>
public sealed class Signature
{
    private readonly byte?[] _bytes;
    private Signature(byte?[] bytes) => _bytes = bytes;

    public int Length => _bytes.Length;
    public byte? this[int index] => _bytes[index];

    public static Signature Parse(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        var tokens = pattern.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
            throw new FormatException("Пустая сигнатура.");

        var bytes = new byte?[tokens.Length];
        for (int i = 0; i < tokens.Length; ++i)
        {
            string token = tokens[i];
            if (token == "??")
                continue;
            if (token.Length != 2 || !byte.TryParse(token, NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture, out byte value))
                throw new FormatException($"Некорректный байт в позиции {i + 1}.");
            bytes[i] = value;
        }

        return new Signature(bytes);
    }
}
