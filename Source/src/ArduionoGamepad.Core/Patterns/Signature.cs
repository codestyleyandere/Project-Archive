using System.Globalization;

namespace ArduionoGamepad.Core.Patterns;

/// <summary>Байтовый шаблон. Каждая пара ?? соответствует ровно одному байту.</summary>
public sealed class Signature
{
    private readonly byte?[] _bytes;
    // Хранит разобранное условие сравнения тестовых байтов.
    private Signature(byte?[] bytes) => _bytes = bytes;

    /// <summary>Количество элементов в проверяемом условии.</summary>
    public int Length => _bytes.Length;
    /// <summary>Значение отдельного элемента в модели теста.</summary>
    public byte? this[int index] => _bytes[index];

    /// <summary>Проверяет корректность текстового представления, отклоняет пустое или некорректное описание.</summary>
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
