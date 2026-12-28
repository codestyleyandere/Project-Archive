using System.Text.Json;
using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Core.Host;

// Сохраняет настройки PvE и подтверждённый прогресс отдельно от итоговых отчётов.

/// <summary>
/// Действующие параметры тренировок и профессий на базе PvE. Именованные копии находятся в FarmPresetStore.
/// </summary>
public sealed class PveStore(string directory)
{
    /// <summary>Идентичность цепочки связана с персонажем и примером, а не с номером вкладки.</summary>
    private sealed record QuestKey(string Character, string Zone, Trail Chain, QuestExample Example, string Context);
    /// <summary>Сохраняет подтверждённые этапы вместе с контекстом конкретной цепочки.</summary>
    private sealed record QuestEntry(QuestKey Key, QuestProgress Progress);
    /// <summary>Необязательные контрольные точки сохраняют совместимость с ранними файлами.</summary>
    private sealed record Catalog(int Version, List<PveProfile> Profiles, List<QuestEntry>? Checkpoints = null);
    private List<QuestEntry> _checkpoints = [];
    private const string Invalid = "Не удалось прочитать pve.json. Проверьте формат и версию. Файл оставлен без изменений.";
    /// <summary>Полный путь к pve.json. Рядом хранятся другие настройки окна.</summary>
    public string FilePath { get; } = Path.Combine(Path.GetFullPath(directory), "pve.json");
    private byte[]? _snapshot;
    private List<PveProfile>? _profiles;

    /// <summary>Читает пару персонаж и специализация или даёт начальный пример без немедленной записи.</summary>
    public PveProfile Load(string character, string spec, string? defaultRotation)
    {
        if (_profiles == null)
        {
            _snapshot = Read();
            _profiles = Decode(_snapshot);
        }
        return _profiles.FirstOrDefault(p => Matches(p, character, spec)) ?? new(character, spec, defaultRotation);
    }

    /// <summary>Обновляет параметры одной специализации, сохраняя контрольные точки заданий.</summary>
    public void Save(PveProfile profile)
    {
        profile.Check();
        if (_profiles == null)
            Load(profile.Character, profile.Spec, profile.Rotation);
        var entries = new List<PveProfile>(_profiles!);
        int index = entries.FindIndex(p => Matches(p, profile.Character, profile.Spec));
        if (index >= 0)
            entries[index] = profile;
        else
            entries.Add(profile);
        if (entries.Count > 128)
            throw new InvalidDataException("В профилях PvE уже 128 специализаций.");
        Write(entries, _checkpoints);
    }

    // У совместной прокачки отдельный контекст, чтобы её шаги не меняли обычную цепочку.
    private static QuestKey Key(PveProfile profile) =>
        profile.Combined
            ? new(profile.Character, profile.UsesQuests ? profile.Quest.Zone : profile.Hunt.Zone,
                profile.UsesQuests ? profile.Quest.Chain : Trail.Ranger, QuestExample.Journey,
                $"Leveling-{profile.Leveling.Job}-{profile.Leveling.Example}")
            : new(profile.Character, profile.Quest.Zone, profile.Quest.Chain, profile.Quest.Example, profile.Mode.ToString());

    /// <summary>Возвращает последнюю отметку нужной цепочки или отсутствие сохранённого шага.</summary>
    public QuestProgress? Progress(PveProfile profile)
    {
        if (_profiles == null)
            Load(profile.Character, profile.Spec, profile.Rotation);
        var key = Key(profile);
        return _checkpoints.FirstOrDefault(q => q.Key == key)?.Progress;
    }

    /// <summary>Заменяет только одну отметку. Пустое значение удаляет её, оставляя соседние цепочки.</summary>
    public void SaveProgress(PveProfile profile, QuestProgress? progress)
    {
        if (Progress(profile) == progress)
            return;
        progress?.Check();
        var key = Key(profile);
        var next = _checkpoints.Where(q => q.Key != key).ToList();
        if (progress != null)
            next.Add(new(key, progress));
        Write(_profiles!, next);
    }

    // Проверяем объём и исходный снимок файла. Обновляем кеш только после успешной записи.
    private void Write(List<PveProfile> entries, List<QuestEntry> checkpoints)
    {
        var catalog = new Catalog(1, entries, checkpoints);
        var next = JsonSerializer.SerializeToUtf8Bytes(catalog, DemoFiles.Json);
        if (next.Length > MaxBytes)
            throw new InvalidDataException("Файл профилей PvE превышает допустимый размер.");
        var current = Read();
        if ((_snapshot == null) != (current == null) || !current.AsSpan().SequenceEqual(_snapshot))
            throw new InvalidDataException("Профили PvE изменились в другом окне. Откройте приложение заново.");
        if (!next.AsSpan().SequenceEqual(current))
            DemoFiles.Save(FilePath, catalog, overwrite: current != null);
        _profiles = entries;
        _checkpoints = checkpoints;
        _snapshot = next;
    }

    /// <summary>Записывает завершённый отчёт отдельным файлом и возвращает его путь.</summary>
    public string SaveReport(PveReport report)
    {
        string path = Path.Combine(Path.GetDirectoryName(FilePath)!, "Reports",
            $"pve-{report.Started:yyyyMMdd-HHmmss}-{report.Id:N}.json");
        DemoFiles.Save(path, report, overwrite: false);
        return path;
    }

    private const int MaxBytes = 4 * 1024 * 1024;
    // Ограничиваем размер до чтения. Отсутствующий каталог допустим при первом запуске.
    private byte[]? Read()
    {
        try
        {
            using var stream = File.OpenRead(FilePath);
            if (stream.Length > MaxBytes)
                throw new InvalidDataException(Invalid);
            var data = new byte[(int)stream.Length];
            stream.ReadExactly(data);
            return data;
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    // Проверяем параметры и уникальность ключей до передачи данных окну.
    private List<PveProfile> Decode(byte[]? bytes)
    {
        if (bytes == null)
            return [];
        try
        {
            var file = JsonSerializer.Deserialize<Catalog>(bytes, DemoFiles.Json);
            if (file is not { Version: 1, Profiles.Count: <= 128 })
                throw new InvalidDataException(Invalid);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in file.Profiles)
            {
                if (entry == null || !seen.Add(entry.Character + "\n" + entry.Spec))
                    throw new InvalidDataException(Invalid);
                entry.Check();
            }
            var keys = new HashSet<QuestKey>();
            foreach (var q in file.Checkpoints ?? [])
            {
                if (q is not { Key: { } key, Progress: { } progress } || !keys.Add(key)
                    || !Enum.IsDefined(key.Chain) || !Enum.IsDefined(key.Example))
                    throw new InvalidDataException(Invalid);
                PveProfile.Text(key.Character, "Персонаж");
                PveProfile.Text(key.Context, "Режим");
                PveProfile.Text(key.Zone, "Зона");
                progress.Check();
            }
            _checkpoints = file.Checkpoints ?? [];
            return file.Profiles;
        }
        catch (JsonException error) { throw new InvalidDataException(Invalid, error); }
    }

    // Регистр букв не создаёт вторую специализацию того же персонажа.
    private static bool Matches(PveProfile p, string character, string spec) =>
        string.Equals(p.Character, character, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(p.Spec, spec, StringComparison.OrdinalIgnoreCase);
}
