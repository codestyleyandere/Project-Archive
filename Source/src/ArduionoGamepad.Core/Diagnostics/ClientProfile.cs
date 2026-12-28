using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ArduionoGamepad.Core.Host;

namespace ArduionoGamepad.Core.Diagnostics;

/// <summary>
/// Отличия локальных сборок клиента. Образец находится в Examples/client-profile.jsonc.
/// Выбранная папка и содержимое журналов в этот профиль не входят.
/// </summary>
public sealed record ClientProfile
{
    /// <summary>Версия формата настроек. Номер игровой сборки хранится отдельно.</summary>
    public required int Version { get; init; }
    /// <summary>Короткая подпись выбранной установки в заголовке.</summary>
    public required string Name { get; init; }
    /// <summary>Версия для сравнения с метаданными файла.</summary>
    public required string ExpectedVersion { get; init; }
    /// <summary>Ожидаемая подпись окна для индикации его наличия.</summary>
    public required string WindowTitle { get; init; }
    /// <summary>Название продукта при проверке метаданных установки.</summary>
    public required string ProductName { get; init; }
    /// <summary>Допустимые имена файлов в папке пользователя без вложенных путей.</summary>
    public required ImmutableArray<string> Executables { get; init; }
    /// <summary>Имя локальной подпапки журналов.</summary>
    public required string LogDirectory { get; init; }
    /// <summary>Файл событий соединения внутри подпапки журналов.</summary>
    public required string ConnectionLog { get; init; }
    /// <summary>Файл учебного разбора событий боя.</summary>
    public required string CombatLog { get; init; }
    /// <summary>Период обновления страницы наблюдения в секундах.</summary>
    public required int RefreshSeconds { get; init; }

    /// <summary>Имя редактируемого файла в папке Config.</summary>
    public const string FileName = "client-profile.jsonc";
    /// <summary>Проверенный образец из ресурсов сборки.</summary>
    public static ClientProfile Default { get; } = Embedded();

    /// <summary>Возвращает имя выбранного журнала. Неизвестный вариант отклоняется.</summary>
    public string Journal(ClientLogKind kind) => kind switch
    {
        ClientLogKind.Connection => ConnectionLog,
        ClientLogKind.Combat => CombatLog,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    // Встроенный пример проходит те же проверки, что и пользовательский файл.
    private static ClientProfile Embedded()
    {
        using var stream = typeof(ClientProfile).Assembly.GetManifestResourceStream(FileName)
            ?? throw new InvalidDataException("В сборке отсутствует " + FileName);
        return Read(stream);
    }

    // При отсутствии файла работает встроенный образец. Ошибку существующего файла увидит пользователь.
    /// <summary>Читает локальный JSON с комментариями. Встроенный вариант используется лишь при отсутствии файла.</summary>
    public static ClientProfile Load(string directory)
    {
        try
        {
            using var file = File.OpenRead(Path.Combine(directory, FileName));
            return Read(file);
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return Default;
        }
    }

    // Отбрасываем дубликаты и незнакомые поля, сохраняя номер строки при ошибке разбора.
    private static ClientProfile Read(Stream stream)
    {
        if (stream.Length is < 1 or > 16384)
            throw new InvalidDataException("Размер профиля должен быть от 1 байта до 16 КиБ.");
        try
        {
            using var json = JsonDocument.Parse(stream, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                MaxDepth = 3
            });
            if (json.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Ожидается один объект JSON.");
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in json.RootElement.EnumerateObject())
                if (!names.Add(field.Name))
                    throw new InvalidDataException("В профиле повторяется поле.");
            var profile = json.RootElement.Deserialize<ClientProfile>(new JsonSerializerOptions
            {
                // JsonElement передаёт сериализатору исходный текст вместе с комментариями.
                ReadCommentHandling = JsonCommentHandling.Skip,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
            }) ?? throw new InvalidDataException("Пустой профиль.");
            profile.Validate();
            return profile;
        }
        catch (JsonException error)
        {
            string where = error.LineNumber is long line ? $" в строке {line + 1}" : "";
            throw new InvalidDataException($"Ошибка JSON{where}. Сверьте поля и типы с примером.", error);
        }
    }

    // Проверяем версию, ограничиваем подписи и не допускаем пути вместо имён файлов.
    internal void Validate()
    {
        if (Version != 1) throw new InvalidDataException("Ожидается версия профиля 1.");
        Label(Name, "name", 40);
        Label(WindowTitle, "windowTitle", 120);
        Label(ProductName, "productName", 120);
        if (!System.Version.TryParse(ExpectedVersion, out var version) || version.Revision < 0)
            throw new InvalidDataException("В expectedVersion нужны четыре числа, например 5.4.8.18414.");
        if (Executables.IsDefaultOrEmpty || Executables.Length > 12)
            throw new InvalidDataException("В executables нужно от 1 до 12 имён файлов.");
        foreach (string file in Executables)
            CheckName(file, "executables", ".exe");
        CheckName(LogDirectory, "logDirectory");
        CheckName(ConnectionLog, "connectionLog", ".log", ".txt");
        CheckName(CombatLog, "combatLog", ".log", ".txt");
        if (string.Equals(ConnectionLog, CombatLog, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Журналам подключения и боя нужны разные имена.");
        if (RefreshSeconds is < 1 or > 60)
            throw new InvalidDataException("Задайте refreshSeconds от 1 до 60.");
    }

    // Отсекаем пустые, слишком длинные и непечатаемые подписи.
    private static void Label(string? value, string field, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value != value.Trim() ||
            value.Any(char.IsControl))
            throw new InvalidDataException($"Проверьте поле {field}. Ожидается одна строка до {limit} знаков.");
    }

    // Здесь допустимы только имена внутри выбранной установки, без переходов в другие папки.
    private static void CheckName(string name, string field, params string[] extensions)
    {
        Label(name, field, 96);
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith('.') ||
            Regex.IsMatch(name, @"\A(CON|NUL|AUX|PRN|COM[1-9]|LPT[1-9])(\.|$)", RegexOptions.IgnoreCase) ||
            (extensions.Length > 0 && !extensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase)))
            throw new InvalidDataException($"Проверьте имя в {field}. Путь указывать нельзя.");
    }
}
