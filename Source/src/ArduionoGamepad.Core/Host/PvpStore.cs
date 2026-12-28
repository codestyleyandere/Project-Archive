using System.Text.Json;
using ArduionoGamepad.Core.Logic.Pvp;

namespace ArduionoGamepad.Core.Host;

// Хранит параметры упражнений по персонажу и специализации. Завершённые матчи записываются отдельно.

/// <summary>Хранилище активных настроек матчей. Восстановление файла само по себе не запускает тренировку.</summary>
public sealed class PvpStore(string directory)
{
    /// <summary>Версия документа относится ко всему списку специализаций.</summary>
    private sealed record FileModel(int Version, List<PvpProfile> Profiles);
    private const string Invalid = "Не удалось прочитать pvp.json. Исходный файл сохранён без изменений.";
    private const int MaxBytes = 512 * 1024;
    private byte[]? _snapshot;
    private List<PvpProfile>? _profiles;
    /// <summary>Файл pvp.json рядом с другими настройками приложения.</summary>
    public string FilePath { get; } = Path.Combine(Path.GetFullPath(directory), "pvp.json");

    /// <summary>Возвращает параметры выбранного персонажа или создаёт в памяти начальный вариант.</summary>
    public PvpProfile Load(string character, string spec, string? rotation)
    {
        if (_profiles == null)
        {
            _snapshot = Read();
            _profiles = Decode(_snapshot);
        }
        return _profiles.Find(p => Same(p, character, spec)) ?? new(character, spec, rotation);
    }

    /// <summary>Проверяет профиль и внешние изменения перед заменой настроек одного персонажа.</summary>
    public void Save(PvpProfile profile)
    {
        profile.Check();
        if (_profiles == null) Load(profile.Character, profile.Spec, profile.Rotation);
        var profiles = new List<PvpProfile>(_profiles!);
        int index = profiles.FindIndex(p => Same(p, profile.Character, profile.Spec));
        if (index < 0) profiles.Add(profile);
        else profiles[index] = profile;
        if (profiles.Count > 128) throw new InvalidDataException("В PvP уже 128 специализаций.");
        var data = new FileModel(1, profiles);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(data, DemoFiles.Json);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Файл профилей PvP слишком большой.");
        var current = Read();
        if ((_snapshot == null) != (current == null) || !current.AsSpan().SequenceEqual(_snapshot))
            throw new InvalidDataException("Настройки PvP изменились в другом окне. Откройте программу заново.");
        if (!bytes.AsSpan().SequenceEqual(current))
            DemoFiles.Save(FilePath, data, overwrite: current != null);
        _snapshot = bytes;
        _profiles = profiles;
    }

    /// <summary>Записывает отдельный итог серии и возвращает путь для интерфейса.</summary>
    public string SaveReport(PvpReport report)
    {
        string path = Path.Combine(Path.GetDirectoryName(FilePath)!, "Reports",
            $"pvp-{report.Started:yyyyMMdd-HHmmss}-{report.Id:N}.json");
        DemoFiles.Save(path, report, overwrite: false);
        return path;
    }

    // Ключ зависит от имени и специализации, но не от регистра букв.
    private static bool Same(PvpProfile p, string character, string spec) =>
        string.Equals(p.Character, character, StringComparison.OrdinalIgnoreCase)
        && string.Equals(p.Spec, spec, StringComparison.OrdinalIgnoreCase);

    // Отклоняем дублирующиеся пары и значения вне допустимых границ.
    private static List<PvpProfile> Decode(byte[]? bytes)
    {
        if (bytes == null) return [];
        try
        {
            var data = JsonSerializer.Deserialize<FileModel>(bytes, DemoFiles.Json);
            if (data is not { Version: 1, Profiles.Count: <= 128 }) throw new InvalidDataException(Invalid);
            var loaded = new List<PvpProfile>();
            foreach (var profile in data.Profiles)
            {
                if (profile == null || loaded.Exists(p => Same(p, profile.Character, profile.Spec)))
                    throw new InvalidDataException(Invalid);
                profile.Check();
                loaded.Add(profile);
            }
            return loaded;
        }
        catch (JsonException ex) { throw new InvalidDataException(Invalid, ex); }
    }

    // Первый запуск без файла допустим. Слишком большой файл оставляем нетронутым.
    private byte[]? Read()
    {
        try
        {
            using var file = File.OpenRead(FilePath);
            if (file.Length > MaxBytes) throw new InvalidDataException(Invalid);
            var bytes = new byte[(int)file.Length];
            file.ReadExactly(bytes);
            return bytes;
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }
}
