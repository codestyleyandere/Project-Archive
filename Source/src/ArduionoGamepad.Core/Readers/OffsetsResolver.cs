using System.Globalization;
using ArduionoGamepad.Core.Memory;
using ArduionoGamepad.Core.Patterns;

namespace ArduionoGamepad.Core.Readers;

// Разбирает таблицу каталога для локальной диагностики. Если данных нет, возвращается именованная ошибка.

/// <summary>Локальный справочник статусов OFFSETS.md. Отсутствующие сведения не вычисляются из демонстрации.</summary>
public sealed class OffsetsResolver
{
    /// <summary>Отдельная строка таблицы и её состояние подтверждения.</summary>
    private sealed record Entry(Signature? Signature, int? Size);
    private readonly Dictionary<string, Entry> _entries;
    /// <summary>Список имён для проверки полноты справочника.</summary>
    public IEnumerable<string> Names => _entries.Keys;

    // В экземпляр попадают уже разобранные строки.
    private OffsetsResolver(Dictionary<string, Entry> entries) => _entries = entries;

    /// <summary>Читает каталог из локального файла и передаёт его на проверку.</summary>
    public static OffsetsResolver Load() =>
        Parse(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "OFFSETS.md")));

    // Проверяет структуру таблицы и сохраняет различие между подтверждённым и неизвестным.
    internal static OffsetsResolver Parse(IEnumerable<string> lines)
    {
        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        bool foundHeader = false, separator = false;
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (!line.StartsWith('|'))
            {
                if (foundHeader)
                    break; // Вторая таблица содержит историю изменений.
                continue;
            }
            if (!line.EndsWith('|'))
                throw new FormatException("Незакрытая строка таблицы OFFSETS.md.");
            string[] cells = line[1..^1].Split('|', StringSplitOptions.TrimEntries);
            if (!foundHeader)
            {
                foundHeader = cells is ["Имя", "Сигнатура", "Размер", "Поля", "Уверенность", "Статус", "Дата"];
                continue;
            }
            if (cells.Length != 7 || cells[0].Length == 0)
                throw new FormatException("Некорректная строка таблицы OFFSETS.md.");
            if (!separator)
            {
                if (!cells.All(cell => cell.Length >= 3 && cell.All(c => c == '-')))
                    throw new FormatException("Пропущен разделитель таблицы OFFSETS.md.");
                separator = true;
                continue;
            }

            string name = cells[0];
            if (cells[5] is not ("TBD" or "VERIFIED"))
                throw new FormatException($"Неизвестный статус «{name}».");
            Signature? signature = null;
            int? size = null;
            if (cells[5] == "VERIFIED" && cells[1] is not ("" or "TBD" or "—"))
            {
                signature = Signature.Parse(cells[1]);
                if (Enumerable.Range(0, signature.Length).All(i => signature[i] is null))
                    throw new FormatException($"В сигнатуре «{name}» нет данных.");
                if (cells[2] != "—")
                {
                    if (!int.TryParse(cells[2], NumberStyles.None, CultureInfo.InvariantCulture, out int count)
                        || count <= 0)
                        throw new FormatException($"Неверный размер «{name}».");
                    size = count;
                }
            }
            if (!entries.TryAdd(name, new Entry(signature, size)))
                throw new FormatException($"Повторная запись «{name}».");
        }
        if (entries.Count == 0)
            throw new FormatException("Таблица OFFSETS.md не найдена или пуста.");
        return new OffsetsResolver(entries);
    }

    /// <summary>Проверяет статус записи. Не означает работоспособность игровой интеграции.</summary>
    public bool IsVerified(string name) =>
        _entries.TryGetValue(name, out Entry? entry) && entry.Signature is not null;

    /// <summary>Неподтверждённый ключ должен приводить к OffsetMissingException.</summary>
    public nuint Resolve(string name, ProcessMemory module)
    {
        if (!_entries.TryGetValue(name, out Entry? entry) || entry.Signature is null)
            throw new OffsetMissingException(name, "Запись отсутствует или имеет статус TBD.");

        byte[] owned = module.ReadBytes(module.MainModuleBase, module.MainModuleSize);
        int index = PatternScanner.FindUnique(owned, entry.Signature);
        if (index < 0 || entry.Size > owned.Length - index)
            throw new OffsetMissingException(name, "В тестовом модуле нет полных данных.");
        return checked(module.MainModuleBase + (nuint)index);
    }
}
