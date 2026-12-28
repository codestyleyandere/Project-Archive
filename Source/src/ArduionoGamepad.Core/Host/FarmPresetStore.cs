using System.Collections.Immutable;
using ArduionoGamepad.Core.Model.Farming;

namespace ArduionoGamepad.Core.Host;

/// <summary>
/// Личная библиотека профилей для выбранной специализации и вида фарма.
/// Создавайте экземпляр при открытии страницы. Повторное открытие перечитывает каталог.
/// </summary>
public sealed class FarmPresetStore
{
    // Владелец нужен только локально. Файл для переноса содержит ровно одну запись.
    private sealed record Entry(string Character, string Spec, FarmPreset Preset);
    /// <summary>Локальная оболочка библиотеки всех персонажей с общей версией формата.</summary>
    private sealed record Catalog(int Version, ImmutableArray<Entry> Entries);
    /// <summary>Пакет одной записи для импорта и экспорта без ключа владельца.</summary>
    private sealed record Transfer(int Version, FarmPreset Preset);
    private readonly LocalCatalog<Catalog> _file;
    private readonly string _character, _spec, _activity;
    private Catalog _catalog;

    /// <summary>До 32 имён в одном занятии у одной пары персонаж и специализация.</summary>
    public const int MaxPerActivity = 32;
    private const int MaxFileBytes = 256 * 1024;
    private const int MaxCatalogBytes = 8 * 1024 * 1024;

    /// <summary>Загружает общий каталог, оставляя в Items только выбранную часть.</summary>
    public FarmPresetStore(string directory, string character, string spec, string activity)
    {
        CheckOwner(character, spec);
        _character = character;
        _spec = spec;
        _activity = activity;
        _file = new(Path.Combine(directory, "farm-profiles.json"), MaxCatalogBytes, CheckCatalog);
        _catalog = _file.Load(new(1, []));
    }

    /// <summary>Выборка в порядке записи. Пустая библиотека не создаёт файл до первого сохранения.</summary>
    public ImmutableArray<FarmPreset> Items => [.. _catalog.Entries.Where(IsHere).Select(e => e.Preset)];

    /// <summary>Записывает самостоятельную копию текущих настроек. Совпадение имени требует решения пользователя.</summary>
    public FarmPreset SaveAs(string name, FarmSetup settings) =>
        Write(new(FarmPreset.CleanName(name), settings), null);

    /// <summary>Меняет только настройки выбранной записи. Исходное имя сохраняется.</summary>
    public FarmPreset Update(string name, FarmSetup settings)
    {
        var entry = Find(name);
        return Write(entry.Preset with { Settings = settings }, entry);
    }

    /// <summary>Меняет только подпись, в том числе регистр букв. Встроенные примеры не меняются.</summary>
    public FarmPreset Rename(string oldName, string newName)
    {
        var entry = Find(oldName);
        return Write(entry.Preset with { Name = FarmPreset.CleanName(newName) }, entry);
    }

    /// <summary>Удаляет копию из каталога, оставляя активный режим, пути и внешние файлы на месте.</summary>
    public void Delete(string name) => Commit(_catalog.Entries.Remove(Find(name)));

    /// <summary>Экспорт одного профиля. Зарезервированное расширение защищает обычные файлы настроек.</summary>
    public void Export(string name, string path, bool overwrite = false)
    {
        var preset = Find(name).Preset;
        string destination = Path.GetFullPath(path);
        if (!destination.EndsWith(".farm.json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Для экспорта выберите файл с окончанием .farm.json.");
        DemoFiles.Save(destination, new Transfer(1, preset), overwrite);
    }

    /// <summary>
    /// Загружает файл в список текущего персонажа. Совпавшие названия дополняет номером.
    /// Профиль будет применён только после отдельной команды пользователя.
    /// </summary>
    public FarmPreset Import(string path)
    {
        var reader = new LocalCatalog<Transfer>(path, MaxFileBytes, value =>
        {
            if (value is not { Version: 1, Preset: not null })
                throw new InvalidDataException("Версия или состав файла профиля не поддерживается.");
            value.Preset.Check();
        });
        var incoming = reader.LoadExisting().Preset;
        EnsureActivity(incoming);
        var taken = Items.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string name = incoming.Name;
        for (int number = 2; taken.Contains(name); number++)
            name = FarmPreset.WithNumber(incoming.Name, number);
        return SaveAs(name, incoming.Settings);
    }

    // Сравнение имён должно одинаково работать при поиске, записи и переименовании.
    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    // Выбираем только текущую тройку из персонажа, специализации и занятия.
    private bool IsHere(Entry e) => Same(e.Character, _character) && Same(e.Spec, _spec) &&
        e.Preset.Settings.ActivityKey() == _activity;

    // Даже при совпадении имени не берём профиль из соседнего списка.
    private Entry Find(string name) => _catalog.Entries.FirstOrDefault(e => IsHere(e) && Same(e.Preset.Name, name))
        ?? throw new InvalidDataException("Выберите профиль из списка.");

    // Тип проверяется и для файлов, и для изменений из окна. Перенос между разными занятиями запрещён.
    private void EnsureActivity(FarmPreset preset)
    {
        if (preset.Settings.ActivityKey() != _activity)
            throw new InvalidDataException("Профиль относится к другому занятию. Выберите соответствующий вид фарма.");
    }

    /// <summary>Вся проверка проходит до замены каталога в памяти и на диске.</summary>
    private FarmPreset Write(FarmPreset preset, Entry? previous)
    {
        preset.Check();
        EnsureActivity(preset);
        if (_catalog.Entries.Any(e => e != previous && IsHere(e) && Same(e.Preset.Name, preset.Name)))
            throw new InvalidDataException("Это имя уже занято. Укажите другое или обновите выбранный профиль.");
        var entry = new Entry(_character, _spec, preset);
        Commit(previous == null ? _catalog.Entries.Add(entry) : _catalog.Entries.Replace(previous, entry));
        return preset;
    }

    // При неудачной записи доступной остаётся последняя прочитанная библиотека.
    private void Commit(ImmutableArray<Entry> entries)
    {
        var next = _catalog with { Entries = entries };
        _file.Save(next);
        _catalog = next;
    }

    // Разделяем ключи переводом строки. В именах и названиях управляющие символы запрещены.
    private static void CheckCatalog(Catalog value)
    {
        if (value.Version != 1 || value.Entries.IsDefault)
            throw new InvalidDataException("Проверьте версию и состав farm-profiles.json.");
        var groups = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in value.Entries)
        {
            if (entry?.Preset == null)
                throw new InvalidDataException("В библиотеке обнаружена пустая запись.");
            CheckOwner(entry.Character, entry.Spec);
            entry.Preset.Check();
            string key = entry.Character + "\n" + entry.Spec + "\n" + entry.Preset.Settings.ActivityKey();
            if (!groups.TryGetValue(key, out var names))
                groups.Add(key, names = new(StringComparer.OrdinalIgnoreCase));
            if (!names.Add(entry.Preset.Name))
                throw new InvalidDataException("Два профиля в одном занятии имеют одинаковое название.");
            if (names.Count > MaxPerActivity)
                throw new InvalidDataException($"Для одного занятия можно сохранить до {MaxPerActivity} профилей.");
        }
    }

    // Недопустимые имена не должны образовать такой же составной ключ, как другая пара.
    private static void CheckOwner(string character, string spec)
    {
        static bool Invalid(string s) => string.IsNullOrWhiteSpace(s) || s.Length > 100 ||
            s.Trim() != s || s.Any(char.IsControl);
        if (Invalid(character) || Invalid(spec))
            throw new InvalidDataException("Выберите персонажа и специализацию.");
    }
}
