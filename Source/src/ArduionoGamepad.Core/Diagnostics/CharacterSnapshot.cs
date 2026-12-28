using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ArduionoGamepad.Core.Host;

namespace ArduionoGamepad.Core.Diagnostics;

/// <summary>
/// Разовая фотография полей персонажа для просмотра пользователем.
/// Состояние хранится на экране диагностики и не используется в тренировочных режимах.
/// </summary>
public sealed record CharacterSnapshot(
    DateTimeOffset CapturedAt, string Build, string Character, string Class, string Specialization,
    int Level, string Zone, int Health, int MaxHealth, string PowerType, int Power, int MaxPower, bool IsExample)
{
    /// <summary>Предельный размер одной строки ручного снимка в байтах UTF-8.</summary>
    public const int MaxBytes = 4096;
    /// <summary>Имя файла сохранённой переменной дополнения. Код Lua из файла не выполняется.</summary>
    public const string AddOnFile = "ArduionoGamepad.lua";
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly Regex SavedLine = new(
        "\\AArduionoGamepadSnapshot[ \\t]*=[ \\t]*\"([^\"\\r\\n]+)\"\\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Читает встроенный образец и помечает его отдельно от данных пользователя.</summary>
    public static CharacterSnapshot Example()
    {
        using var file = typeof(CharacterSnapshot).Assembly.GetManifestResourceStream("character-snapshot.txt")
            ?? throw new InvalidDataException("В сборке отсутствует пример персонажа.");
        using var reader = new StreamReader(file, Utf8);
        return Parse(reader.ReadToEnd()) with { IsExample = true };
    }

    // Не ищем учётные записи на диске. Открываем только явно выбранный документ.
    /// <summary>
    /// Разбирает локальный текстовый файл или единственную строку SavedVariables с проверкой размера и
    /// кодировки.
    /// </summary>
    public static CharacterSnapshot FromFile(string path)
    {
        if (!Path.IsPathFullyQualified(path) || string.IsNullOrWhiteSpace(Path.GetDirectoryName(path)))
            throw new InvalidDataException("Выберите локальный файл снимка.");
        string root = ClientInstallation.LocalFolder(Path.GetDirectoryName(path)!);
        string name = Path.GetFileName(path);
        bool saved = name.Equals(AddOnFile, StringComparison.OrdinalIgnoreCase);
        if ((!saved && !name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidDataException($"Выберите {AddOnFile} из SavedVariables или текстовый файл .txt.");

        using var file = new FileStream(Path.Combine(root, name), FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        long length = file.Length;
        if (length is < 1 or > MaxBytes)
            throw new InvalidDataException("Ожидается один снимок размером до 4 КиБ.");
        var bytes = new byte[(int)length];
        file.ReadExactly(bytes);
        if (file.Length != length)
            throw new IOException("Файл меняется. Повторите попытку после сохранения.");
        string text;
        try { text = Utf8.GetString(bytes).TrimStart('\uFEFF').Trim(); }
        catch (DecoderFallbackException ex) { throw new InvalidDataException("Нужен текст UTF-8.", ex); }
        if (!saved) return Parse(text);

        // SavedVariables для этого аддона содержит только одно присваивание. Lua здесь не исполняется.
        var match = SavedLine.Match(text);
        if (!match.Success)
            throw new InvalidDataException("Нужен файл из SavedVariables. Создайте снимок командой /agp.");
        return Parse(match.Groups[1].Value);
    }

    /// <summary>Разбор версии AGP1. Порядок полей задаёт функция capture в клиентском аддоне.</summary>
    public static CharacterSnapshot Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxBytes || Encoding.UTF8.GetByteCount(text) > MaxBytes)
            throw new InvalidDataException("Вставьте строку из окна /agp размером до 4 КиБ.");
        string[] fields = text.Trim().Split('~');
        if (fields.Length != 13 || fields[0] is not ("AGP1" or "AGP1-DEMO"))
            throw new InvalidDataException("Ожидается одна полная строка AGP1. Повторите /agp и скопируйте её целиком.");
        if (!long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out long seconds)
            || seconds is < 1 or > 253402214399)
            throw new InvalidDataException("В снимке неверная дата.");
        if (!Version.TryParse(fields[2], out var build) || build.Revision < 0 || build.ToString() != fields[2])
            throw new InvalidDataException("В снимке нет полной версии клиента.");

        int Number(int index, string name, int min, int max)
        {
            if (!int.TryParse(fields[index], NumberStyles.None, CultureInfo.InvariantCulture, out int number)
                || number < min || number > max)
                throw new InvalidDataException($"Проверьте поле «{name}» в снимке.");
            return number;
        }

        string Label(int index)
        {
            string value = fields[index];
            if (value.Length is < 1 or > 100 || value.Trim() != value || value.Any(c =>
                char.IsControl(c) || c is '"' or '\\' or '|' || char.GetUnicodeCategory(c) is
                    UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
                throw new InvalidDataException("В снимке пустая или некорректная подпись.");
            return value;
        }

        int maxHealth = Number(9, "Максимум здоровья", 1, int.MaxValue);
        int maxPower = Number(12, "Максимум ресурса", 0, int.MaxValue);
        return new(DateTimeOffset.FromUnixTimeSeconds(seconds), fields[2], Label(3), Label(4), Label(5),
            Number(6, "Уровень", 1, 255), Label(7), Number(8, "Здоровье", 0, maxHealth), maxHealth,
            Label(10), Number(11, "Ресурс", 0, maxPower), maxPower, fields[0] == "AGP1-DEMO");
    }
}
